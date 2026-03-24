using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using EREAD.Models;
using VersOne.Epub;

namespace EREAD.Services;

public class EpubImportService
{
    private const string TocFileName = "toc.json";

    public async Task<LibraryBook> ImportAsync(FileResult file)
    {
        var bookId = Guid.NewGuid().ToString("N");
        var booksDir = Path.Combine(FileSystem.AppDataDirectory, "books");
        var bookDir = Path.Combine(booksDir, bookId);
        Directory.CreateDirectory(bookDir);

        var epubPath = Path.Combine(bookDir, "book.epub");
        await using (var input = await file.OpenReadAsync())
        await using (var output = File.Create(epubPath))
            await input.CopyToAsync(output);

        var contentDir = Path.Combine(bookDir, "content");
        if (Directory.Exists(contentDir))
            Directory.Delete(contentDir, recursive: true);
        Directory.CreateDirectory(contentDir);

        ZipFile.ExtractToDirectory(epubPath, contentDir, overwriteFiles: true);

        var book = await EpubReader.ReadBookAsync(epubPath);

        var title = string.IsNullOrWhiteSpace(book.Title) ? "Без названия" : book.Title;
        var author = "Неизвестный автор";
        if (book.AuthorList != null && book.AuthorList.Count > 0)
            author = string.Join(", ", book.AuthorList.Where(x => !string.IsNullOrWhiteSpace(x)));

        var coverPath = await TrySaveCoverAsync(bookDir, book);

        // ✅ TOC (по ReadingOrder — максимально совместимо)
        var toc = BuildTocFromReadingOrder(book);
        await SaveTocAsync(bookDir, toc);

        // ✅ Стартовая глава (анти-оглавление/аннотация)
        var startIndex = FindBestStartIndex(book);

        // ✅ Генерация общего book.html (внутренности санитизируются)
        var bookHtmlPath = Path.Combine(bookDir, "book.html");
        var html = BuildFullBookHtml(book, contentDir);
        await File.WriteAllTextAsync(bookHtmlPath, html, Encoding.UTF8);

        return new LibraryBook
        {
            Id = bookId,
            Title = title,
            Author = author,
            FolderPath = bookDir,
            CoverPath = coverPath,
            BookHtmlPath = bookHtmlPath,
            StartChapterIndex = startIndex,
            LastPage = -1,
            TotalPages = -1,
            LastOpenedUtc = DateTime.UtcNow
        };
    }

    private static async Task SaveTocAsync(string bookDir, List<TocItem> toc)
    {
        try
        {
            var tocPath = Path.Combine(bookDir, TocFileName);
            var json = JsonSerializer.Serialize(toc, new JsonSerializerOptions { WriteIndented = false });
            await File.WriteAllTextAsync(tocPath, json, Encoding.UTF8);
        }
        catch
        {
            // TOC не критичен
        }
    }

    private static List<TocItem> BuildTocFromReadingOrder(EpubBook book)
    {
        var result = new List<TocItem>();

        var list = book.ReadingOrder;
        if (list == null || list.Count == 0)
            return result;

        for (int i = 0; i < list.Count; i++)
        {
            var raw = list[i].Content ?? "";
            if (string.IsNullOrWhiteSpace(raw))
                continue;

            var title = TryExtractChapterTitle(raw);
            if (string.IsNullOrWhiteSpace(title))
                title = $"Глава {i + 1}";

            result.Add(new TocItem
            {
                ChapterIndex = i,
                Title = title.Trim()
            });
        }

        if (result.Count == 0)
            result.Add(new TocItem { ChapterIndex = 0, Title = "Начало" });

        return result;
    }

    private static string TryExtractChapterTitle(string rawHtml)
    {
        // 1) первый h1/h2/h3
        var m = Regex.Match(rawHtml, @"<(h1|h2|h3)\b[^>]*>(?<t>.*?)</\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (m.Success)
        {
            var t = HtmlToPlainText(m.Groups["t"].Value);
            if (!string.IsNullOrWhiteSpace(t))
                return Shorten(t, 80);
        }

        // 2) <title>
        m = Regex.Match(rawHtml, @"<title\b[^>]*>(?<t>.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (m.Success)
        {
            var t = HtmlToPlainText(m.Groups["t"].Value);
            if (!string.IsNullOrWhiteSpace(t))
                return Shorten(t, 80);
        }

        // 3) первые слова текста
        var plain = HtmlToPlainText(rawHtml);
        if (!string.IsNullOrWhiteSpace(plain))
        {
            var firstLine = plain.Split('\n').Select(x => x.Trim()).FirstOrDefault(x => x.Length >= 3) ?? "";
            if (!string.IsNullOrWhiteSpace(firstLine))
                return Shorten(firstLine, 80);
        }

        return "";
    }

    private static string Shorten(string s, int max)
    {
        s = s.Trim();
        if (s.Length <= max) return s;
        return s.Substring(0, max).TrimEnd() + "…";
    }

    private static int FindBestStartIndex(EpubBook book)
    {
        var list = book.ReadingOrder;
        if (list == null || list.Count == 0) return 0;

        for (int i = 0; i < list.Count; i++)
        {
            var html = list[i].Content ?? "";
            var text = HtmlToPlainText(html);

            if (text.Length < 400) continue;

            var low = text.ToLowerInvariant();
            if (low.Contains("оглавление")) continue;
            if (low.Contains("contents")) continue;
            if (low.Contains("annotation")) continue;
            if (low.StartsWith("cover")) continue;

            return i;
        }

        return 0;
    }

    private static string BuildFullBookHtml(EpubBook book, string contentRoot)
    {
        var list = book.ReadingOrder;
        if (list == null || list.Count == 0)
            return WrapOuterHtml("<p>Пустая книга или не удалось прочитать EPUB.</p>");

        var sb = new StringBuilder();

        for (int i = 0; i < list.Count; i++)
        {
            var raw = list[i].Content ?? "";
            if (string.IsNullOrWhiteSpace(raw))
                continue;

            var filePath = list[i].FileName ?? "";
            var itemDir = Path.GetDirectoryName(filePath)?.Replace('\\', '/') ?? "";

            // 1) <body> + вырезаем <script> как базовый слой
            var inner = ExtractBodyInnerHtml(raw);

            // 2) переписываем относительные ссылки в file://
            inner = RewriteRelativeUrls(inner, contentRoot, itemDir);

            // 3) санитизация: on*, iframe/object/embed, javascript:, @import и т.п.
            inner = HtmlSanitizer.SanitizeFragment(inner);

            sb.AppendLine($@"<div id=""ch-{i}"" class=""eread-anchor""></div>");
            sb.AppendLine(inner);
            sb.AppendLine(@"<div class=""eread-sep""></div>");
        }

        return WrapOuterHtml(sb.ToString());
    }

    private static string RewriteRelativeUrls(string html, string contentRoot, string itemDir)
    {
        if (string.IsNullOrWhiteSpace(html))
            return html;

        string MakeAbsFileUrl(string rel)
        {
            rel = rel.Trim().Trim('\"', '\'', ' ');
            if (string.IsNullOrWhiteSpace(rel))
                return rel;

            if (rel.StartsWith("#") ||
                rel.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ||
                rel.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                rel.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                rel.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
                return rel;

            var combined = Path.GetFullPath(Path.Combine(contentRoot, itemDir, rel.Replace('/', Path.DirectorySeparatorChar)));
            var uri = new Uri(combined);
            return uri.AbsoluteUri;
        }

        html = Regex.Replace(html, @"\bsrc\s*=\s*(['""])(.*?)\1", m =>
        {
            var q = m.Groups[1].Value;
            var v = m.Groups[2].Value;
            return $"src={q}{MakeAbsFileUrl(v)}{q}";
        }, RegexOptions.IgnoreCase);

        html = Regex.Replace(html, @"\bhref\s*=\s*(['""])(.*?)\1", m =>
        {
            var q = m.Groups[1].Value;
            var v = m.Groups[2].Value;
            if (v.StartsWith("#")) return m.Value;
            return $"href={q}{MakeAbsFileUrl(v)}{q}";
        }, RegexOptions.IgnoreCase);

        html = Regex.Replace(html, @"url\(\s*(['""]?)(.*?)\1\s*\)", m =>
        {
            var v = m.Groups[2].Value;
            return $"url('{MakeAbsFileUrl(v)}')";
        }, RegexOptions.IgnoreCase);

        return html;
    }

    private static string WrapOuterHtml(string innerHtml)
    {
        // CSP: блокируем сеть и фреймы; разрешаем inline CSS/JS (наш движок),
        // file:/data: для ресурсов (картинки/шрифты).
        return $@"
<!DOCTYPE html>
<html>
<head>
<meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width, initial-scale=1.0, maximum-scale=1.0, user-scalable=no"">
<meta http-equiv=""Content-Security-Policy"" content=""default-src 'none'; img-src file: data:; style-src 'unsafe-inline' file: data:; font-src file: data:; script-src 'unsafe-inline'; connect-src 'none'; media-src file: data:; frame-src 'none'"">
<style>
  html, body {{
    height: 100%;
    margin: 0;
    padding: 0;
    overflow: hidden;
    background: #121212;
    touch-action: none;
  }}

  #viewport {{
    position: fixed;
    left: 0; top: 0; right: 0; bottom: 0;
    overflow: hidden;
    background: #121212;
  }}

  #stage {{
    height: 100%;
    will-change: transform;
    transform: translate3d(0px,0,0);
  }}

  #book {{
    height: 100%;
    box-sizing: border-box;

    padding: 16px;
    color: #EDEDED;
    font-family: -apple-system, Roboto, Arial, sans-serif;
    line-height: 1.65;
    font-size: 18px;

    column-fill: auto;
  }}

  img {{ max-width: 100%; height: auto; }}
  a {{ color: #8ab4f8; }}
  p {{ margin: 0 0 12px 0; }}

  .eread-anchor {{ display:block; height:1px; }}
  .eread-sep {{ height:12px; }}
</style>
</head>

<body>
  <div id=""viewport"">
    <div id=""stage"">
      <div id=""book"">{innerHtml}</div>
    </div>
  </div>

<script>
(function() {{
  const viewport = document.getElementById('viewport');
  const stage = document.getElementById('stage');
  const book = document.getElementById('book');

  const PAD = 16;
  const GAP = PAD * 2;

  let currentPage = 0;
  let pageStep = 1; 
  let total = 1;

  let rafId = 0;
  let pendingPx = 0;

  let dragging = false;
  let moved = false;
  let startX = 0, startY = 0;
  let startT = 0;

  let notifyTimer = 0;
  let lastSentPage = -1;
  let lastSentTotal = -1;

  function clamp(v, min, max) {{
    return Math.max(min, Math.min(max, v));
  }}

  function pageToX(p) {{
    return -Math.round(p * pageStep);
  }}

  function applyTransform(px, animate) {{
    stage.style.transition = animate ? 'transform 140ms ease-out' : 'none';
    stage.style.transform = 'translate3d(' + Math.round(px) + 'px,0,0)';
  }}

  function setTransform(px, animate) {{
    pendingPx = px;
    if (rafId) return;
    rafId = requestAnimationFrame(() => {{
      rafId = 0;
      applyTransform(pendingPx, animate);
    }});
  }}

  function scheduleNotify() {{
    if (notifyTimer) return;
    notifyTimer = setTimeout(() => {{
      notifyTimer = 0;
      if (currentPage === lastSentPage && total === lastSentTotal) return;
      lastSentPage = currentPage;
      lastSentTotal = total;
      window.location.href = 'eread://progress?page=' + encodeURIComponent(currentPage) + '&total=' + encodeURIComponent(total);
    }}, 120);
  }}

  function applyPage(p, animate=true) {{
    currentPage = clamp(p, 0, total - 1);
    setTransform(pageToX(currentPage), animate);
    scheduleNotify();
  }}

  function measureInternal() {{
    const vw = viewport.clientWidth || window.innerWidth || 1;

    pageStep = vw;

    const colW = Math.max(80, vw - (PAD * 2));
    book.style.columnWidth = colW + 'px';
    book.style.columnGap = GAP + 'px';

    const rawFullW = book.scrollWidth || vw;
    const pages = Math.max(1, Math.ceil(rawFullW / vw));
    const fullW = pages * vw;

    total = pages;
    stage.style.width = fullW + 'px';
  }}

  function measureKeepPx() {{
    const prevOffsetPx = currentPage * pageStep;

    measureInternal();

    const newPage = (pageStep <= 0) ? 0 : Math.round(prevOffsetPx / pageStep);
    currentPage = clamp(newPage, 0, total - 1);

    setTransform(pageToX(currentPage), false);
    scheduleNotify();
  }}

  function measureNoKeep() {{
    measureInternal();
    currentPage = clamp(currentPage, 0, total - 1);
    setTransform(pageToX(currentPage), false);
    scheduleNotify();
  }}

  function onTouchStart(e) {{
    const t = e.touches && e.touches[0];
    if (!t) return;

    dragging = true;
    moved = false;
    startT = Date.now();
    startX = t.clientX;
    startY = t.clientY;

    setTransform(pageToX(currentPage), false);
  }}

  function onTouchMove(e) {{
    if (!dragging) return;

    const t = e.touches && e.touches[0];
    if (!t) return;

    const dx = t.clientX - startX;
    const dy = t.clientY - startY;

    if (Math.abs(dx) > 10 || Math.abs(dy) > 10) moved = true;

    setTransform(pageToX(currentPage) + dx, false);

    if (Math.abs(dx) > Math.abs(dy) && Math.abs(dx) > 10) {{
      e.preventDefault();
    }}
  }}

  function onTouchEnd(e) {{
    if (!dragging) return;
    dragging = false;

    const t = (e.changedTouches && e.changedTouches[0]) || null;
    const endX = t ? t.clientX : startX;
    const endY = t ? t.clientY : startY;

    const dx = endX - startX;
    const dy = endY - startY;

    const absDx = Math.abs(dx);
    const absDy = Math.abs(dy);
    const dt = Date.now() - startT;

    if (absDx > 45 && absDx > absDy) {{
      e.preventDefault();
      if (dx < 0) applyPage(currentPage + 1, true);
      else applyPage(currentPage - 1, true);
      return;
    }}

    const isTap = !moved && absDx < 10 && absDy < 10 && dt < 350;
    if (isTap) {{
      e.preventDefault();

      const w = viewport.clientWidth || 1;
      const x = endX;

      const leftZone = w * 0.30;
      const rightZone = w * 0.70;

      if (x < leftZone) {{ applyPage(currentPage - 1, true); return; }}
      if (x > rightZone) {{ applyPage(currentPage + 1, true); return; }}

      window.location.href = 'eread://toggleui';
      return;
    }}

    applyPage(currentPage, true);
  }}

  function onClick(ev) {{
    const x = ev.clientX;
    const w = viewport.clientWidth || 1;

    const leftZone = w * 0.30;
    const rightZone = w * 0.70;

    if (x < leftZone) {{ applyPage(currentPage - 1, true); return; }}
    if (x > rightZone) {{ applyPage(currentPage + 1, true); return; }}

    window.location.href = 'eread://toggleui';
  }}

  function goToAnchor(anchorId) {{
    const el = document.getElementById(anchorId);
    if (!el) return;
    const absLeft = el.offsetLeft || 0;
    const targetPage = Math.floor(absLeft / pageStep);
    applyPage(targetPage, false);
  }}

  window.EREAD = {{
    getPage: () => currentPage,
    getTotalPages: () => total,
    setPage: (p) => applyPage(parseInt(p, 10) || 0, true),
    goToAnchor: (id) => goToAnchor(id),
    remeasurePx: () => measureKeepPx()
  }};

  viewport.addEventListener('touchstart', onTouchStart, {{ passive: true }});
  viewport.addEventListener('touchmove', onTouchMove, {{ passive: false }});
  viewport.addEventListener('touchend', onTouchEnd, {{ passive: false }});
  viewport.addEventListener('click', onClick, {{ passive: true }});

  measureNoKeep();
  setTimeout(() => measureKeepPx(), 40);
  window.addEventListener('resize', () => measureKeepPx());

  const imgs = book.querySelectorAll('img');
  if (imgs && imgs.length) {{
    let tmr = 0;
    imgs.forEach(img => {{
      img.addEventListener('load', () => {{
        if (tmr) clearTimeout(tmr);
        tmr = setTimeout(() => measureKeepPx(), 80);
      }});
      img.addEventListener('error', () => {{
        if (tmr) clearTimeout(tmr);
        tmr = setTimeout(() => measureKeepPx(), 80);
      }});
    }});
  }}
}})();
</script>

</body>
</html>";
    }

    private static string ExtractBodyInnerHtml(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return "";

        html = Regex.Replace(html, @"<script\b[^>]*>.*?</script>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);

        var m = Regex.Match(html, @"<body\b[^>]*>(.*?)</body>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (m.Success) return m.Groups[1].Value;

        return html;
    }

    private static string HtmlToPlainText(string html)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";

        html = Regex.Replace(html, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"</p>", "\n\n", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"</div>", "\n", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"</(h1|h2|h3|h4|h5|h6)>", "\n\n", RegexOptions.IgnoreCase);

        var text = Regex.Replace(html, @"<[^>]+>", "");
        text = WebUtility.HtmlDecode(text);
        text = text.Replace("\r\n", "\n").Replace("\r", "\n");
        text = text.Replace('\u00A0', ' ');

        while (text.Contains("\n\n\n")) text = text.Replace("\n\n\n", "\n\n");
        while (text.Contains("  ")) text = text.Replace("  ", " ");

        return text.Trim();
    }

    private static string DetectImageExtension(byte[] bytes)
    {
        if (bytes.Length >= 8 &&
            bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47 &&
            bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
            return ".png";

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xD8)
            return ".jpg";

        if (bytes.Length >= 3 && bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46)
            return ".gif";

        return ".jpg";
    }

    private static async Task<string> TrySaveCoverAsync(string bookDir, EpubBook book)
    {
        try
        {
            byte[]? bytes = null;

            if (book.CoverImage != null && book.CoverImage.Length > 16)
                bytes = book.CoverImage;

            if (bytes == null && book.Content?.Images != null && book.Content.Images.Count > 0)
            {
                var img = book.Content.Images.Values.FirstOrDefault();
                if (img?.Content != null && img.Content.Length > 16)
                    bytes = img.Content;
            }

            if (bytes == null) return "";

            var ext = DetectImageExtension(bytes);
            var path = Path.Combine(bookDir, "cover" + ext);
            await File.WriteAllBytesAsync(path, bytes);
            return path;
        }
        catch
        {
            return "";
        }
    }
}

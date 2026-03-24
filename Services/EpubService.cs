using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using VersOne.Epub;

namespace EREAD.Services;

public class EpubService
{
    private static string? _cachedPath;
    private static EpubBook? _cachedBook;

    public async Task<string> CopyToAppDataAsync(FileResult file)
    {
        var targetPath = Path.Combine(FileSystem.AppDataDirectory, file.FileName);

        await using var input = await file.OpenReadAsync();
        await using var output = File.Create(targetPath);
        await input.CopyToAsync(output);

        return targetPath;
    }

    public async Task<string> ReadBookTitleAsync(string epubPath)
    {
        var book = await LoadBookAsync(epubPath);
        return book.Title ?? "";
    }

    public async Task<int> FindBestStartIndexAsync(string epubPath)
    {
        var book = await LoadBookAsync(epubPath);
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

    public async Task<string> GetFullBookHtmlAsync(string epubPath)
    {
        var book = await LoadBookAsync(epubPath);
        var list = book.ReadingOrder;

        if (list == null || list.Count == 0)
            return WrapOuterHtml("<p>Пустая книга или не удалось прочитать EPUB.</p>");

        var sb = new StringBuilder();

        for (int i = 0; i < list.Count; i++)
        {
            var raw = list[i].Content ?? "";
            if (string.IsNullOrWhiteSpace(raw))
                continue;

            var inner = ExtractBodyInnerHtml(raw);

            sb.AppendLine($@"<div id=""ch-{i}"" class=""eread-anchor""></div>");
            sb.AppendLine(inner);
            sb.AppendLine(@"<div class=""eread-sep""></div>");
        }

        return WrapOuterHtml(sb.ToString());
    }

    private async Task<EpubBook> LoadBookAsync(string epubPath)
    {
        if (_cachedBook != null && string.Equals(_cachedPath, epubPath, StringComparison.OrdinalIgnoreCase))
            return _cachedBook;

        _cachedBook = await EpubReader.ReadBookAsync(epubPath);
        _cachedPath = epubPath;
        return _cachedBook;
    }

    // ======= ЖЁСТКАЯ постраничная пагинация + тапы/свайпы =======
    // + стабильный прогресс (eread://progress?page=..&total=..)
    private static string WrapOuterHtml(string innerHtml)
    {
        return $@"
<!DOCTYPE html>
<html>
<head>
<meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width, initial-scale=1.0, maximum-scale=1.0, user-scalable=no"">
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

    column-width: calc(100vw - 32px);
    column-gap: 32px;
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

  let startX = 0, startY = 0;
  let dragging = false;

  let currentPage = 0;
  let pageW = 1;
  let total = 1;

  let notifyTimer = 0;
  let lastSentPage = -1;
  let lastSentTotal = -1;

  function clamp(v, min, max) {{
    return Math.max(min, Math.min(max, v));
  }}

  function pageToX(p) {{
    // округляем, чтобы не накапливались дробные пиксели (и не ""уплывало"")
    return -Math.round(p * pageW);
  }}

  function setTransform(px, animate) {{
    stage.style.transition = animate ? 'transform 160ms ease-out' : 'none';
    stage.style.transform = 'translate3d(' + Math.round(px) + 'px,0,0)';
  }}

  function scheduleNotify() {{
    if (notifyTimer) return;
    notifyTimer = setTimeout(() => {{
      notifyTimer = 0;
      if (currentPage === lastSentPage && total === lastSentTotal) return;
      lastSentPage = currentPage;
      lastSentTotal = total;
      // отправка в MAUI через Navigating
      window.location.href = 'eread://progress?page=' + encodeURIComponent(currentPage) + '&total=' + encodeURIComponent(total);
    }}, 120);
  }}

  function applyPage(p, animate=true) {{
    currentPage = clamp(p, 0, total - 1);
    setTransform(pageToX(currentPage), animate);
    scheduleNotify();
  }}

  function measure(keepProgress=true) {{
    const prevTotal = total;
    const prevPage = currentPage;
    const prevRatio = (prevTotal <= 1) ? 0 : (prevPage / (prevTotal - 1));

    pageW = viewport.clientWidth || window.innerWidth || 1;

    // Важно: scrollWidth может ""подрасти"" после загрузки картинок/шрифтов
    const fullW = book.scrollWidth || pageW;
    total = Math.max(1, Math.ceil(fullW / pageW));

    // ширина stage — реальная ширина колоночного контента
    stage.style.width = fullW + 'px';

    if (keepProgress) {{
      const newPage = (total <= 1) ? 0 : Math.round(prevRatio * (total - 1));
      currentPage = clamp(newPage, 0, total - 1);
    }} else {{
      currentPage = clamp(currentPage, 0, total - 1);
    }}

    setTransform(pageToX(currentPage), false);
    scheduleNotify();
  }}

  // === жесты: 1 свайп = 1 страница ===
  function onTouchStart(e) {{
    if (!e.touches || e.touches.length === 0) return;
    dragging = true;
    startX = e.touches[0].clientX;
    startY = e.touches[0].clientY;
    setTransform(pageToX(currentPage), false);
    e.preventDefault();
  }}

  function onTouchMove(e) {{
    if (!dragging || !e.touches || e.touches.length === 0) return;

    const x = e.touches[0].clientX;
    const dx = x - startX;

    // подтягивание во время жеста (но переключение всё равно строго 1 страницу)
    setTransform(pageToX(currentPage) + dx, false);

    e.preventDefault();
  }}

  function onTouchEnd(e) {{
    if (!dragging) return;
    dragging = false;

    const endX = (e.changedTouches && e.changedTouches.length) ? e.changedTouches[0].clientX : startX;
    const endY = (e.changedTouches && e.changedTouches.length) ? e.changedTouches[0].clientY : startY;

    const dx = endX - startX;
    const dy = endY - startY;

    const absDx = Math.abs(dx);
    const absDy = Math.abs(dy);

    if (absDx > 45 && absDx > absDy) {{
      if (dx < 0) applyPage(currentPage + 1, true);
      else applyPage(currentPage - 1, true);
    }} else {{
      applyPage(currentPage, true);
    }}

    e.preventDefault();
  }}

  // === тап-зоны: left prev / right next / center fullscreen ===
  function onClick(ev) {{
    const x = ev.clientX;
    const w = viewport.clientWidth || 1;

    const leftZone = w * 0.30;
    const rightZone = w * 0.70;

    if (x < leftZone) {{
      applyPage(currentPage - 1, true);
      return;
    }}
    if (x > rightZone) {{
      applyPage(currentPage + 1, true);
      return;
    }}

    window.location.href = 'eread://toggleui';
  }}

  // Переход к якорю ch-{{i}} (только для первого открытия)
  function goToAnchor(anchorId) {{
    const el = document.getElementById(anchorId);
    if (!el) return;

    const absLeft = el.offsetLeft || 0;
    const targetPage = Math.floor(absLeft / pageW);
    applyPage(targetPage, false);
  }}

  // Прямой переход на страницу (восстановление прогресса)
  function goToPage(p) {{
    applyPage(parseInt(p || '0', 10) || 0, false);
  }}

  window.EREAD = {{
    next: () => applyPage(currentPage + 1, true),
    prev: () => applyPage(currentPage - 1, true),
    setPage: (p) => applyPage(parseInt(p, 10) || 0, true),
    getPage: () => currentPage,
    getTotalPages: () => total,
    goToAnchor: (id) => goToAnchor(id),
    goToPage: (p) => goToPage(p),
    remeasure: () => measure(true)
  }};

  viewport.addEventListener('touchstart', onTouchStart, {{ passive: false }});
  viewport.addEventListener('touchmove', onTouchMove, {{ passive: false }});
  viewport.addEventListener('touchend', onTouchEnd, {{ passive: false }});
  viewport.addEventListener('click', onClick, {{ passive: true }});

  // Первый замер
  measure(false);

  // Resize — пересчитать, но сохранить прогресс по проценту
  window.addEventListener('resize', function() {{
    measure(true);
  }});

  // Картинки могут ""расширить"" scrollWidth после загрузки => пересчитать
  const imgs = book.querySelectorAll('img');
  if (imgs && imgs.length) {{
    let t = 0;
    imgs.forEach(img => {{
      img.addEventListener('load', () => {{
        if (t) clearTimeout(t);
        t = setTimeout(() => measure(true), 80);
      }});
      img.addEventListener('error', () => {{
        if (t) clearTimeout(t);
        t = setTimeout(() => measure(true), 80);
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
        if (m.Success)
            return m.Groups[1].Value;

        return html;
    }

    private static string HtmlToPlainText(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return "";

        html = Regex.Replace(html, @"<head\b[^>]*>.*?</head>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        html = Regex.Replace(html, @"<style\b[^>]*>.*?</style>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        html = Regex.Replace(html, @"<script\b[^>]*>.*?</script>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);

        html = Regex.Replace(html, @"<(br|br\s*/)\s*>", "\n", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"</(p|div|section|article|li)>", "\n", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"</(h1|h2|h3|h4|h5|h6)>", "\n\n", RegexOptions.IgnoreCase);

        var text = Regex.Replace(html, @"<[^>]+>", "");
        text = WebUtility.HtmlDecode(text);
        text = text.Replace("\r\n", "\n").Replace("\r", "\n");
        text = text.Replace('\u00A0', ' ');

        while (text.Contains("\n\n\n"))
            text = text.Replace("\n\n\n", "\n\n");

        while (text.Contains("  "))
            text = text.Replace("  ", " ");

        return text.Trim();
    }
}

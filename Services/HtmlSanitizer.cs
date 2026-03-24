using System.Text.RegularExpressions;

namespace EREAD.Services;

/// <summary>
/// Очень консервативная санитизация HTML-фрагментов из EPUB.
/// Цель: НЕ дать выполнить произвольный JS/HTML-tricks внутри WebView.
/// Мы оставляем базовую разметку и стили, но:
/// - вырезаем опасные теги (script/iframe/object/embed/...),
/// - вырезаем on* обработчики,
/// - блокируем javascript:/vbscript:/data:text/html,
/// - вычищаем @import и опасные url() из style/style-атрибутов.
/// </summary>
public static class HtmlSanitizer
{
    private static readonly Regex ScriptTag = new(@"<script\b[^>]*>.*?</script>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    // link разрешаем ТОЛЬКО rel=stylesheet, остальные link вырезаем (meta/base и т.д. тоже вырезаем)
    private static readonly Regex DangerousTags = new(
        @"</?(?:iframe|frame|frameset|object|embed|applet|meta|base|form|input|button|textarea|select|option|link\b(?![^>]*\brel\s*=\s*(['""]?)stylesheet\1))[^>]*>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex EventHandlers = new(@"\son\w+\s*=\s*(?:""[^""]*""|'[^']*'|[^\s>]+)", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex HrefSrcAttr = new(@"\b(?<attr>href|src)\s*=\s*(?<q>['""])(?<v>.*?)(\k<q>)", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex StyleAttr = new(@"\sstyle\s*=\s*(?<q>['""])(?<v>.*?)(\k<q>)", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex StyleTag = new(@"<style\b[^>]*>(?<css>.*?)</style>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex CssImport = new(@"@import\s+[^;]+;", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex CssUrl = new(@"url\(\s*(?<q>['""]?)(?<v>.*?)(\k<q>)\s*\)", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    public static string SanitizeFragment(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return string.Empty;

        // 1) script выкидываем полностью
        html = ScriptTag.Replace(html, "");

        // 2) опасные теги вырезаем
        html = DangerousTags.Replace(html, "");

        // 3) inline on* handlers
        html = EventHandlers.Replace(html, "");

        // 4) чистим href/src
        html = HrefSrcAttr.Replace(html, m =>
        {
            var attr = m.Groups["attr"].Value;
            var q = m.Groups["q"].Value;
            var v = (m.Groups["v"].Value ?? "").Trim();

            if (!IsSafeUrl(v))
            {
                // безопасный no-op
                return $"{attr}={q}#{q}";
            }

            return m.Value;
        });

        // 5) style="..."
        html = StyleAttr.Replace(html, m =>
        {
            var q = m.Groups["q"].Value;
            var v = m.Groups["v"].Value ?? "";
            v = SanitizeCss(v);
            return $" style={q}{v}{q}";
        });

        // 6) <style>...</style>
        html = StyleTag.Replace(html, m =>
        {
            var css = m.Groups["css"].Value ?? "";
            css = SanitizeCss(css);
            return $"<style>{css}</style>";
        });

        return html;
    }

    private static bool IsSafeUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return true;

        var u = url.Trim();

        if (u.StartsWith("#"))
            return true;

        if (u.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            return true;

        if (u.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            // запрещаем data:text/html и xhtml
            if (u.StartsWith("data:text/html", StringComparison.OrdinalIgnoreCase))
                return false;
            if (u.StartsWith("data:application/xhtml+xml", StringComparison.OrdinalIgnoreCase))
                return false;
            return true;
        }

        if (u.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) ||
            u.StartsWith("vbscript:", StringComparison.OrdinalIgnoreCase))
            return false;

        // сеть запрещаем
        if (u.StartsWith("http:", StringComparison.OrdinalIgnoreCase) ||
            u.StartsWith("https:", StringComparison.OrdinalIgnoreCase) ||
            u.StartsWith("//"))
            return false;

        // относительные пути — ок (они перепишутся в file:// раньше)
        return true;
    }

    private static string SanitizeCss(string css)
    {
        if (string.IsNullOrWhiteSpace(css))
            return string.Empty;

        css = CssImport.Replace(css, "");

        css = CssUrl.Replace(css, m =>
        {
            var v = (m.Groups["v"].Value ?? "").Trim();
            if (!IsSafeUrl(v))
                return "url('')";
            return $"url('{v}')";
        });

        return css;
    }
}

using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using EREAD.Models;
using EREAD.Services;

namespace EREAD.ViewModels;

public class ReaderViewModel : BindableObject, IQueryAttributable
{
    private readonly LibraryStorageService _storage;
    private readonly FontInstallService _fontInstall;
    private readonly IProgressSaveDebouncer _progressDebouncer;

    private string? _bookId;
    private LibraryBook? _book;

    private bool _queryHasStartIndex;
    private bool _queryHasRestorePage;

    private const string TocFileName = "toc.json";

    public UrlWebViewSource WebSource { get; } = new UrlWebViewSource();

    private string _bookTitle = "";
    public string BookTitle
    {
        get => _bookTitle;
        set { _bookTitle = value; OnPropertyChanged(); }
    }

    public string? CurrentBookId => _bookId;
    public LibraryBook? CurrentBook => _book;
    public string? CurrentCoverPath => _book?.CoverPath;

    private string _statusText = "";
    public string StatusText
    {
        get => _statusText;
        set { _statusText = value; OnPropertyChanged(); }
    }

    // ✅ NEW: 0..1 progress for thin ProgressBar in TopBar
    private double _readingProgress = 0;
    public double ReadingProgress
    {
        get => _readingProgress;
        set
        {
            var v = value;
            if (double.IsNaN(v) || double.IsInfinity(v)) v = 0;
            v = Math.Max(0, Math.Min(1, v));
            if (Math.Abs(_readingProgress - v) < 0.000001) return;
            _readingProgress = v;
            OnPropertyChanged();
        }
    }

    public int StartIndex { get; private set; } = 0;
    public int RestorePage { get; private set; } = -1;

    // ===== TOC =====
    public ObservableCollection<TocItem> TocItems { get; } = new();

    public event Action<int>? NavigateToChapterRequested;

    public Command<TocItem> GoToTocItemCommand { get; }

    // ===== Reader options =====
    public ObservableCollection<string> BackgroundOptions { get; } = new();
    public ObservableCollection<string> TextColorOptions { get; } = new();
    public ObservableCollection<int> FontSizeOptions { get; } = new();
    public ObservableCollection<ReaderFont> Fonts { get; } = new();

    private string _selectedBackground = "#000000";
    public string SelectedBackground
    {
        get => _selectedBackground;
        private set
        {
            if (_selectedBackground == value) return;
            _selectedBackground = value;
            Preferences.Default.Set(BgPrefKey, _selectedBackground);
            OnPropertyChanged();
        }
    }

    private string _selectedTextColor = "#FFFFFF";
    public string SelectedTextColor
    {
        get => _selectedTextColor;
        private set
        {
            if (_selectedTextColor == value) return;
            _selectedTextColor = value;
            Preferences.Default.Set(TextPrefKey, _selectedTextColor);
            OnPropertyChanged();
        }
    }

    private int _selectedFontSizePx = 15;
    public int SelectedFontSizePx
    {
        get => _selectedFontSizePx;
        private set
        {
            if (_selectedFontSizePx == value) return;
            _selectedFontSizePx = value;
            Preferences.Default.Set(FontSizePrefKey, _selectedFontSizePx);
            OnPropertyChanged();
        }
    }

    private ReaderFont? _selectedFont;
    public ReaderFont? SelectedFont
    {
        get => _selectedFont;
        private set
        {
            if (_selectedFont == value) return;
            _selectedFont = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedFontName));
        }
    }

    public string SelectedFontName => SelectedFont?.DisplayName ?? "";

    private const string BgPrefKey = "reader_bg";
    private const string TextPrefKey = "reader_text";
    private const string FontSizePrefKey = "reader_font_size";
    private const string FontPrefKey = "reader_font";

    private const string UserTouchedBgKey = "reader_user_touched_bg";
    private const string UserTouchedTextKey = "reader_user_touched_text";

    private bool _applyingAutoRules = false;

    private static readonly Dictionary<string, string> _fontDataUriCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object _fontCacheLock = new();

    public ReaderViewModel(
        LibraryStorageService storage,
        FontInstallService fontInstall,
        IProgressSaveDebouncer progressDebouncer)
    {
        _storage = storage;
        _fontInstall = fontInstall;
        _progressDebouncer = progressDebouncer;

        GoToTocItemCommand = new Command<TocItem>(item =>
        {
            if (item == null) return;
            NavigateToChapterRequested?.Invoke(item.ChapterIndex);
        });

        BuildOptions();
        BuildFonts();

        LoadPrefs();
        ApplyThemeDefaultsIfNeeded();
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        _queryHasStartIndex = false;
        _queryHasRestorePage = false;

        if (query.TryGetValue("bookId", out var idObj) && idObj is string id)
            _bookId = id;

        if (TryGetInt(query, "startIndex", out var si))
        {
            StartIndex = Math.Max(0, si);
            _queryHasStartIndex = true;
        }

        if (TryGetInt(query, "restorePage", out var rp))
        {
            RestorePage = rp;
            _queryHasRestorePage = true;
        }
    }

    private static bool TryGetInt(IDictionary<string, object> query, string key, out int value)
    {
        value = 0;
        if (!query.TryGetValue(key, out var obj) || obj == null) return false;

        try
        {
            if (obj is int i) { value = i; return true; }
            if (obj is long l) { value = (int)l; return true; }

            var str = obj as string ?? obj.ToString();
            if (string.IsNullOrWhiteSpace(str)) return false;

            if (int.TryParse(str, out var parsed))
            {
                value = parsed;
                return true;
            }
        }
        catch { }

        return false;
    }

    public async Task LoadAsync()
    {
        if (string.IsNullOrWhiteSpace(_bookId))
            return;

        _book = await _storage.GetBookAsync(_bookId);
        if (_book == null)
            return;

        if (!_queryHasRestorePage && _book.LastPage >= 0)
            RestorePage = _book.LastPage;

        if (!_queryHasStartIndex)
            StartIndex = Math.Max(0, _book.StartChapterIndex);

        BookTitle = _book.Title ?? "Книга";

        // для Android WebView надёжнее file:// uri
        try { WebSource.Url = new Uri(_book.BookHtmlPath).AbsoluteUri; }
        catch { WebSource.Url = _book.BookHtmlPath; }

        await LoadTocAsync();

        var total = _book.TotalPages;

        StatusText = (total > 0)
            ? $"Стр. {Math.Max(1, RestorePage + 1)} / {total}"
            : $"Стр. {Math.Max(1, RestorePage + 1)}";

        // ✅ NEW: progress for TopBar thin ProgressBar
        if (total > 0)
            ReadingProgress = Math.Max(0, Math.Min(1, (Math.Max(1, RestorePage + 1)) / (double)total));
        else
            ReadingProgress = 0;
    }

    private async Task LoadTocAsync()
    {
        TocItems.Clear();
        if (_book == null) return;

        try
        {
            var tocPath = Path.Combine(_book.FolderPath, TocFileName);
            if (!File.Exists(tocPath))
                return;

            var json = await File.ReadAllTextAsync(tocPath, Encoding.UTF8);
            var items = JsonSerializer.Deserialize<List<TocItem>>(json) ?? new List<TocItem>();

            foreach (var it in items)
            {
                if (it == null) continue;
                if (string.IsNullOrWhiteSpace(it.Title))
                    it.Title = $"Глава {it.ChapterIndex + 1}";
                TocItems.Add(it);
            }
        }
        catch
        {
            // не критично
        }
    }

    private void LoadPrefs()
    {
        SelectedBackground = NormalizeHex(Preferences.Default.Get(BgPrefKey, SelectedBackground));
        SelectedTextColor = NormalizeHex(Preferences.Default.Get(TextPrefKey, SelectedTextColor));
        SelectedFontSizePx = Preferences.Default.Get(FontSizePrefKey, SelectedFontSizePx);

        var fontId = Preferences.Default.Get(FontPrefKey, "");
        SelectedFont = !string.IsNullOrWhiteSpace(fontId)
            ? (Fonts.FirstOrDefault(f => f.Id == fontId) ?? Fonts.FirstOrDefault())
            : Fonts.FirstOrDefault();
    }

    public void ApplyThemeDefaultsIfNeeded()
    {
        var userTouchedBg = Preferences.Default.Get(UserTouchedBgKey, false);
        var userTouchedText = Preferences.Default.Get(UserTouchedTextKey, false);

        var theme = Application.Current?.RequestedTheme ?? AppTheme.Unspecified;
        if (theme == AppTheme.Unspecified) return;

        if (!userTouchedBg)
            SelectedBackground = (theme == AppTheme.Dark) ? "#000000" : "#FFFFFF";

        if (!userTouchedText)
            SelectedTextColor = (theme == AppTheme.Dark) ? "#FFFFFF" : "#000000";
    }

    public async Task EnsureFontsInstalledAsync()
    {
        var files = Fonts
            .SelectMany(f => new[] { f.RegularFileName, f.BoldFileName })
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct()
            .ToList();

        await _fontInstall.EnsureInstalledAsync(files!);
    }

    public async Task SetFontAsync(string fontId, WebView webView)
    {
        var font = Fonts.FirstOrDefault(f => f.Id == fontId);
        if (font == null) return;

        SelectedFont = font;
        Preferences.Default.Set(FontPrefKey, font.Id);

        await EnsureFontsInstalledAsync();
        await ApplyAllReaderStylesAsync(webView);
    }

    public async Task SetBackgroundAsync(string bgHex, WebView webView)
    {
        if (string.IsNullOrWhiteSpace(bgHex)) return;

        Preferences.Default.Set(UserTouchedBgKey, true);
        SelectedBackground = NormalizeHex(bgHex);

        ApplyAutoContrastRule("bg");
        await ApplyAllReaderStylesAsync(webView);
    }

    public async Task SetTextColorAsync(string textHex, WebView webView)
    {
        if (string.IsNullOrWhiteSpace(textHex)) return;

        Preferences.Default.Set(UserTouchedTextKey, true);
        SelectedTextColor = NormalizeHex(textHex);

        ApplyAutoContrastRule("text");
        await ApplyAllReaderStylesAsync(webView);
    }

    public async Task SetFontSizeAsync(int sizePx, WebView webView)
    {
        if (sizePx <= 0) return;
        SelectedFontSizePx = sizePx;
        await ApplyAllReaderStylesAsync(webView);
    }

    public async Task ApplyAllReaderStylesAsync(WebView webView)
    {
        var bg = SelectedBackground;
        var text = SelectedTextColor;
        var size = SelectedFontSizePx;

        var fontCss = await BuildFontFaceCssAsync();

        var css = $@"
{fontCss}
html, body {{
  background: {bg} !important;
}}
#viewport, #book {{
  background: {bg} !important;
  color: {text} !important;
  font-size: {size}px !important;
  line-height: 1.65 !important;
}}
#book * {{
  color: {text} !important;
}}
a {{
  color: {text} !important;
  text-decoration: underline;
}}
";

        var js = $@"
(function(){{
  try {{
    var id = 'eread-user-style';
    var st = document.getElementById(id);
    if (!st) {{
      st = document.createElement('style');
      st.id = id;
      document.head.appendChild(st);
    }}
    st.textContent = {JsonSerializer.Serialize(css)};
    if (window.EREAD && window.EREAD.remeasurePx) {{
      setTimeout(function(){{ try{{ window.EREAD.remeasurePx(); }}catch(e){{}} }}, 40);
    }}
  }} catch(e) {{}}
}})();
";
        try { await webView.EvaluateJavaScriptAsync(js); } catch { }
    }

    public async Task RestorePositionAsync(WebView webView)
    {
        var targetPage = RestorePage;
        var startIndex = StartIndex;

        if (targetPage < 0 && _book != null && _book.LastPage >= 0)
            targetPage = _book.LastPage;

        var js = $@"
(function() {{
  var page = {targetPage};
  var startIndex = {startIndex};

  function tryRestore() {{
    try {{
      if (!window.EREAD) return false;

      if (page >= 0 && window.EREAD.setPage) {{
        window.EREAD.setPage(page);

        setTimeout(function() {{
          try {{
            if (window.EREAD.getPage && page > 0) {{
              var cur = window.EREAD.getPage();
              if (cur === 0 && page > 0) window.EREAD.setPage(page - 1);
            }}
          }} catch(e) {{}}
        }}, 120);

      }} else if (window.EREAD.goToAnchor) {{
        window.EREAD.goToAnchor('ch-' + startIndex);
      }}

      if (window.EREAD.remeasurePx) {{
        setTimeout(function() {{ try{{ window.EREAD.remeasurePx(); }}catch(e){{}} }}, 60);
        setTimeout(function() {{ try{{ window.EREAD.remeasurePx(); }}catch(e){{}} }}, 220);
      }}
      return true;
    }} catch(e) {{
      return false;
    }}
  }}

  if (tryRestore()) return;

  var tries = 0;
  var t = setInterval(function() {{
    tries++;
    if (tryRestore() || tries > 80) clearInterval(t);
  }}, 50);
}})();
";
        try { await webView.EvaluateJavaScriptAsync(js); } catch { }
    }

    public Task OnProgressAsync(int page, int total)
    {
        RestorePage = page;

        if (_book != null)
        {
            _book.LastPage = page;
            if (total > 0)
                _book.TotalPages = total;

            _book.LastOpenedUtc = DateTime.UtcNow;

            // ✅ твой ожидаемый контракт Submit(book)
            try { _progressDebouncer.Submit(_book); } catch { }
        }

        if (total > 0)
        {
            StatusText = $"Стр. {Math.Max(1, page + 1)} / {total}";
            ReadingProgress = Math.Max(0, Math.Min(1, (Math.Max(1, page + 1)) / (double)total));
        }
        else
        {
            StatusText = $"Стр. {Math.Max(1, page + 1)}";
            ReadingProgress = 0;
        }

        return Task.CompletedTask;
    }

    public async Task ForcePullOnceAsync(WebView webView)
    {
        try { await SaveProgressNowAsync(); } catch { }
        try { await ApplyAllReaderStylesAsync(webView); } catch { }
    }

    public async Task SaveProgressNowAsync()
    {
        if (_book == null) return;

        _book.LastPage = RestorePage;
        _book.LastOpenedUtc = DateTime.UtcNow;

        // ✅ твой ожидаемый контракт FlushAsync(bookId)
        try
        {
            await _progressDebouncer.FlushAsync(_book.Id);
        }
        catch
        {
            // fallback на твой старый путь
            try { await _storage.SaveProgressAsync(_book.Id, RestorePage); } catch { }
        }
    }

    private async Task<string> BuildFontFaceCssAsync()
    {
        var font = SelectedFont;
        if (font == null)
            return "";

        var regular = await LoadFontAsDataUriCachedAsync(font.RegularFileName);
        var bold = await LoadFontAsDataUriCachedAsync(font.BoldFileName);

        var sb = new StringBuilder();

        if (!string.IsNullOrWhiteSpace(regular))
        {
            sb.AppendLine($@"
@font-face {{
  font-family: '{font.CssFamily}';
  font-style: normal;
  font-weight: 400;
  src: url('{regular}');
}}");
        }

        if (!string.IsNullOrWhiteSpace(bold))
        {
            sb.AppendLine($@"
@font-face {{
  font-family: '{font.CssFamily}';
  font-style: normal;
  font-weight: 700;
  src: url('{bold}');
}}");
        }

        sb.AppendLine($@"
#book, #book * {{
  font-family: '{font.CssFamily}', -apple-system, Roboto, Arial, sans-serif !important;
}}");

        return sb.ToString();
    }

    private async Task<string> LoadFontAsDataUriCachedAsync(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return "";

        lock (_fontCacheLock)
        {
            if (_fontDataUriCache.TryGetValue(fileName, out var cached))
                return cached;
        }

        try
        {
            var path = Path.Combine(FileSystem.AppDataDirectory, "fonts", fileName);
            if (!File.Exists(path))
                return "";

            var bytes = await File.ReadAllBytesAsync(path);
            if (bytes.Length < 16) return "";

            var mime = GetFontMime(fileName);
            var base64 = Convert.ToBase64String(bytes);
            var dataUri = $"data:{mime};base64,{base64}";

            lock (_fontCacheLock)
            {
                _fontDataUriCache[fileName] = dataUri;
            }

            return dataUri;
        }
        catch
        {
            return "";
        }
    }

    private static string GetFontMime(string fileName)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        return ext switch
        {
            ".ttf" => "font/ttf",
            ".otf" => "font/otf",
            ".woff" => "font/woff",
            ".woff2" => "font/woff2",
            _ => "application/octet-stream"
        };
    }

    private void BuildOptions()
    {
        BackgroundOptions.Clear();
        TextColorOptions.Clear();
        FontSizeOptions.Clear();

        BackgroundOptions.Add("#000000");
        BackgroundOptions.Add("#121212");
        BackgroundOptions.Add("#FFFFFF");
        BackgroundOptions.Add("#F7F3E9");

        TextColorOptions.Add("#FFFFFF");
        TextColorOptions.Add("#EDEDED");
        TextColorOptions.Add("#000000");
        TextColorOptions.Add("#2B2B2B");

        FontSizeOptions.Add(12);
        FontSizeOptions.Add(13);
        FontSizeOptions.Add(14);
        FontSizeOptions.Add(15);
        FontSizeOptions.Add(16);
        FontSizeOptions.Add(17);
        FontSizeOptions.Add(18);
        FontSizeOptions.Add(19);
        FontSizeOptions.Add(20);
        FontSizeOptions.Add(22);
        FontSizeOptions.Add(24);
    }

    private void BuildFonts()
    {
        Fonts.Clear();

        Fonts.Add(new ReaderFont
        {
            Id = "Inter",
            DisplayName = "Inter",
            CssFamily = "Inter",
            RegularFileName = "Inter-Regular.otf",
            BoldFileName = "Inter-SemiBold.otf",
            PreviewFontAlias = "InterRegular",
            IsSerif = false
        });

        Fonts.Add(new ReaderFont
        {
            Id = "Lora",
            DisplayName = "Lora",
            CssFamily = "Lora",
            RegularFileName = "Lora.ttf",
            BoldFileName = "Lora.ttf",
            PreviewFontAlias = "LoraRegular",
            IsSerif = true
        });

        Fonts.Add(new ReaderFont
        {
            Id = "Merriweather",
            DisplayName = "Merriweather",
            CssFamily = "Merriweather",
            RegularFileName = "Merriweather-Regular.ttf",
            BoldFileName = "Merriweather-Bold.ttf",
            PreviewFontAlias = "MerriweatherRegular",
            IsSerif = true
        });

        Fonts.Add(new ReaderFont
        {
            Id = "Montserrat",
            DisplayName = "Montserrat",
            CssFamily = "Montserrat",
            RegularFileName = "Montserrat-Regular.ttf",
            BoldFileName = "Montserrat-Bold.ttf",
            PreviewFontAlias = "MontserratRegular",
            IsSerif = false
        });

        Fonts.Add(new ReaderFont
        {
            Id = "NotoSerif",
            DisplayName = "Noto Serif",
            CssFamily = "Noto Serif",
            RegularFileName = "NotoSerif-Regular.ttf",
            BoldFileName = "NotoSerif-Bold.ttf",
            PreviewFontAlias = "NotoSerifRegular",
            IsSerif = true
        });

        Fonts.Add(new ReaderFont
        {
            Id = "OpenSans",
            DisplayName = "Open Sans",
            CssFamily = "Open Sans",
            RegularFileName = "OpenSans-Regular.ttf",
            BoldFileName = "OpenSans-Semibold.ttf",
            PreviewFontAlias = "OpenSansRegular",
            IsSerif = false
        });

        Fonts.Add(new ReaderFont
        {
            Id = "PTSerif",
            DisplayName = "PT Serif",
            CssFamily = "PT Serif",
            RegularFileName = "PT_Serif-Web-Regular.ttf",
            BoldFileName = "PT_Serif-Web-Bold.ttf",
            PreviewFontAlias = "PTSerifRegular",
            IsSerif = true
        });

        Fonts.Add(new ReaderFont
        {
            Id = "Roboto",
            DisplayName = "Roboto",
            CssFamily = "Roboto",
            RegularFileName = "Roboto.ttf",
            BoldFileName = "Roboto.ttf",
            PreviewFontAlias = "RobotoRegular",
            IsSerif = false
        });

        Fonts.Add(new ReaderFont
        {
            Id = "SourceSerif4",
            DisplayName = "Source Serif 4",
            CssFamily = "Source Serif 4",
            RegularFileName = "SourceSerif4-Regular.ttf",
            BoldFileName = "SourceSerif4-Bold.ttf",
            PreviewFontAlias = "SourceSerif4Regular",
            IsSerif = true
        });

        if (SelectedFont == null)
            SelectedFont = Fonts.FirstOrDefault();
    }

    private static string NormalizeHex(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return "#000000";

        var h = hex.Trim();
        if (!h.StartsWith("#"))
            h = "#" + h;

        if (h.Length == 4)
            h = $"#{h[1]}{h[1]}{h[2]}{h[2]}{h[3]}{h[3]}";

        return h;
    }

    private void ApplyAutoContrastRule(string changed)
    {
        if (_applyingAutoRules) return;

        try
        {
            _applyingAutoRules = true;

            if (changed == "bg")
            {
                var bgIsLight = IsLightColor(SelectedBackground);
                SelectedTextColor = bgIsLight ? "#000000" : "#FFFFFF";
            }
            else if (changed == "text")
            {
                var textIsLight = IsLightColor(SelectedTextColor);
                SelectedBackground = textIsLight ? "#000000" : "#FFFFFF";
            }
        }
        finally
        {
            _applyingAutoRules = false;
        }
    }

    private static bool IsLightColor(string hex)
    {
        try
        {
            hex = NormalizeHex(hex);
            var r = Convert.ToInt32(hex.Substring(1, 2), 16);
            var g = Convert.ToInt32(hex.Substring(3, 2), 16);
            var b = Convert.ToInt32(hex.Substring(5, 2), 16);

            var lum = (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255.0;
            return lum > 0.6;
        }
        catch
        {
            return false;
        }
    }
}

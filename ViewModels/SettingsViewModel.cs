using EREAD.Helpers;
using EREAD.Services;
using EREAD.Views;
using Microsoft.Maui.ApplicationModel;
using System.Linq;
using System.Windows.Input;

namespace EREAD.ViewModels;

public class SettingsViewModel : BindableObject
{
    private readonly LibraryStorageService _storage;

    private const string ThemeKey = "app_theme";
    private const string FlipStyleKey = "reader_flip_style";
    private const string ReadingStyleKey = "reader_reading_style";

    // ✅ локально храним текущий выбранный акцент (точно для UI)
    private string _accentRaw = "default";

    public ICommand BackCommand { get; }

    public Brush AccentPreviewBrush => new SolidColorBrush(AccentPreviewColor);
    public ICommand PickAccentCommand { get; }
    public ICommand SetAccentCommand { get; }
    public ICommand ResetAccentCommand { get; }

    public ICommand ClearCacheCommand { get; }
    public ICommand DeleteAllBooksCommand { get; }
    public ICommand OpenSupportCommand { get; }

    public SettingsViewModel(LibraryStorageService storage)
    {
        _storage = storage;

        BackCommand = new Command(async () =>
        {
            try { await Shell.Current.GoToAsync(".."); } catch { }
        });

        PickAccentCommand = new Command(async () => await PickAccentAsync());
        SetAccentCommand = new Command<string>(hex => ApplyAccentHex(hex));
        ResetAccentCommand = new Command(() => ApplyAccentDefault());

        ClearCacheCommand = new Command(async () => await ClearCacheAsync());
        DeleteAllBooksCommand = new Command(async () => await DeleteAllBooksAsync());
        OpenSupportCommand = new Command(async () => await OpenSupportAsync());

        Refresh();
    }

    // 0) Профиль
    public string ProfileTitle => "Профиль";
    public string ProfileSubtitle => "Скоро появится";

    // 1) Тема
    public IList<string> ThemeOptions { get; } = new List<string>
    {
        "Как в системе",
        "Светлая",
        "Тёмная"
    };

    private int _themeSelectedIndex;
    public int ThemeSelectedIndex
    {
        get => _themeSelectedIndex;
        set
        {
            if (_themeSelectedIndex == value) return;
            _themeSelectedIndex = value;
            OnPropertyChanged();

            var raw = value switch
            {
                1 => "light",
                2 => "dark",
                _ => "system"
            };

            Preferences.Default.Set(ThemeKey, raw);
            ThemeService.ApplyTheme(raw);

            OnPropertyChanged(nameof(ThemeStatusText));

            // если дефолтный акцент зависит от темы — обновим плашку
            if (string.Equals(_accentRaw, "default", StringComparison.OrdinalIgnoreCase))
                NotifyAccentChanged();
        }
    }

    public string ThemeStatusText
    {
        get
        {
            var raw = Preferences.Default.Get(ThemeKey, "dark").ToLowerInvariant();
            return raw switch
            {
                "light" => "Светлая",
                "dark" => "Тёмная",
                _ => "Как в системе"
            };
        }
    }

    // 2) Акцент
    public string AccentStatusText
        => string.Equals(_accentRaw, "default", StringComparison.OrdinalIgnoreCase) ? "По умолчанию" : _accentRaw;

    public Color AccentPreviewColor
    {
        get
        {
            if (string.Equals(_accentRaw, "default", StringComparison.OrdinalIgnoreCase))
            {
                // дефолт можно взять из ресурсов (если есть) — иначе фоллбек
                if (Application.Current?.Resources.TryGetValue("FabBackgroundColor", out var v) == true && v is Color c)
                    return c;

                return Colors.MediumPurple;
            }

            try { return Color.FromArgb(Norm(_accentRaw)); }
            catch { return Colors.MediumPurple; }
        }
    }

    // ✓ галочки на 8 базовых
    public string SelectedAccentHex => Norm(AccentColorService.GetSavedAccentHexOrNull());

    private static string Norm(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return "";
        hex = hex.Trim().ToUpperInvariant();
        if (!hex.StartsWith("#")) hex = "#" + hex;
        return hex;
    }

    public bool IsAccent1Selected => SelectedAccentHex == "#512BD4";
    public bool IsAccent2Selected => SelectedAccentHex == "#0A84FF";
    public bool IsAccent3Selected => SelectedAccentHex == "#34C759";
    public bool IsAccent4Selected => SelectedAccentHex == "#FF9500";
    public bool IsAccent5Selected => SelectedAccentHex == "#FF2D55";
    public bool IsAccent6Selected => SelectedAccentHex == "#FF3B30";
    public bool IsAccent7Selected => SelectedAccentHex == "#00C7BE";
    public bool IsAccent8Selected => SelectedAccentHex == "#8E8E93";

    private void NotifyAccentChanged()
    {
        OnPropertyChanged(nameof(AccentStatusText));
        OnPropertyChanged(nameof(AccentPreviewColor));
        OnPropertyChanged(nameof(AccentPreviewBrush));
        OnPropertyChanged(nameof(SelectedAccentHex));
        OnPropertyChanged(nameof(IsAccent1Selected));
        OnPropertyChanged(nameof(IsAccent2Selected));
        OnPropertyChanged(nameof(IsAccent3Selected));
        OnPropertyChanged(nameof(IsAccent4Selected));
        OnPropertyChanged(nameof(IsAccent5Selected));
        OnPropertyChanged(nameof(IsAccent6Selected));
        OnPropertyChanged(nameof(IsAccent7Selected));
        OnPropertyChanged(nameof(IsAccent8Selected));
    }

    private async Task PickAccentAsync()
    {
        try
        {
            var current = AccentColorService.GetSavedAccentHexOrNull();

            // ✅ после фикса XAML (Orientation) палитра будет открываться
            var picked = await AccentPickerPage.PickAsync(current);

            if (string.IsNullOrWhiteSpace(picked))
                return;

            if (string.Equals(picked, "default", StringComparison.OrdinalIgnoreCase))
            {
                ApplyAccentDefault();
                return;
            }

            ApplyAccentHex(picked);
        }
        catch (Exception ex)
        {
            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                var page = Application.Current?.Windows.FirstOrDefault()?.Page;
                if (page != null)
                    await page.DisplayAlertAsync("Ошибка", ex.Message, "OK");
            });
        }
    }

    private void ApplyAccentDefault()
    {
        AccentColorService.SetDefault();
        _accentRaw = "default";

        MainThread.BeginInvokeOnMainThread(NotifyAccentChanged);
    }

    private void ApplyAccentHex(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return;

        var normalized = Norm(hex);
        AccentColorService.SetAccent(normalized);

        _accentRaw = normalized;

        MainThread.BeginInvokeOnMainThread(NotifyAccentChanged);
    }

    // 3) Перелистывание
    public IList<string> PageFlipOptions { get; } = new List<string> { "Нет", "Стандартный", "Книжный", "Размытие" };

    private int _pageFlipSelectedIndex;
    public int PageFlipSelectedIndex
    {
        get => _pageFlipSelectedIndex;
        set
        {
            if (_pageFlipSelectedIndex == value) return;
            _pageFlipSelectedIndex = value;
            OnPropertyChanged();

            var raw = value switch
            {
                1 => "standard",
                2 => "book",
                3 => "blur",
                _ => "none"
            };

            Preferences.Default.Set(FlipStyleKey, raw);
        }
    }

    // 4) Стиль чтения
    public IList<string> ReadingStyleOptions { get; } = new List<string> { "Горизонтальные страницы", "Вертикальная прокрутка" };

    private int _readingStyleSelectedIndex;
    public int ReadingStyleSelectedIndex
    {
        get => _readingStyleSelectedIndex;
        set
        {
            if (_readingStyleSelectedIndex == value) return;
            _readingStyleSelectedIndex = value;
            OnPropertyChanged();

            var raw = value == 1 ? "vertical" : "horizontal";
            Preferences.Default.Set(ReadingStyleKey, raw);

            OnPropertyChanged(nameof(IsPageFlipEnabled));

            if (!IsPageFlipEnabled)
                PageFlipSelectedIndex = 0;
        }
    }

    public bool IsPageFlipEnabled => ReadingStyleSelectedIndex == 0;

    // 6) Очистка кеша
    private async Task ClearCacheAsync()
    {
        try
        {
            var page = Application.Current?.Windows.FirstOrDefault()?.Page;
            if (page == null) return;

            var ok = await page.DisplayAlertAsync("Очистить кеш",
                "Будут удалены временные файлы приложения (CacheDirectory).",
                "Очистить", "Отмена");

            if (!ok) return;

            DeleteDirectoryContents(FileSystem.CacheDirectory);
            await page.DisplayAlertAsync("Готово", "Кеш очищен.", "OK");
        }
        catch { }
    }

    // 7) Удалить все книги
    private async Task DeleteAllBooksAsync()
    {
        try
        {
            var page = Application.Current?.Windows.FirstOrDefault()?.Page;
            if (page == null) return;

            var ok = await page.DisplayAlertAsync("Удалить все книги",
                "Будут удалены все импортированные книги.\nЭто действие нельзя отменить.",
                "Удалить", "Отмена");

            if (!ok) return;

            var booksDir = Path.Combine(FileSystem.AppDataDirectory, "books");
            if (Directory.Exists(booksDir))
                Directory.Delete(booksDir, true);

            Directory.CreateDirectory(booksDir);

            await page.DisplayAlertAsync("Готово", "Все книги удалены.", "OK");
        }
        catch { }
    }

    // 9) Поддержка
    private async Task OpenSupportAsync()
    {
        try { await Launcher.OpenAsync(new Uri("https://t.me/jrwolw")); }
        catch { }
    }

    public void Refresh()
    {
        var themeRaw = Preferences.Default.Get(ThemeKey, "dark").ToLowerInvariant();
        _themeSelectedIndex = themeRaw switch
        {
            "light" => 1,
            "dark" => 2,
            _ => 0
        };
        OnPropertyChanged(nameof(ThemeSelectedIndex));
        OnPropertyChanged(nameof(ThemeStatusText));

        // ✅ актуальный акцент — из сервиса
        var saved = AccentColorService.GetSavedAccentHexOrNull();
        _accentRaw = string.IsNullOrWhiteSpace(saved) ? "default" : Norm(saved);
        NotifyAccentChanged();

        var readingRaw = Preferences.Default.Get(ReadingStyleKey, "horizontal").ToLowerInvariant();
        _readingStyleSelectedIndex = readingRaw == "vertical" ? 1 : 0;
        OnPropertyChanged(nameof(ReadingStyleSelectedIndex));
        OnPropertyChanged(nameof(IsPageFlipEnabled));

        var flipRaw = Preferences.Default.Get(FlipStyleKey, "standard").ToLowerInvariant();
        _pageFlipSelectedIndex = flipRaw switch
        {
            "none" => 0,
            "standard" => 1,
            "book" => 2,
            "blur" => 3,
            _ => 1
        };
        if (!IsPageFlipEnabled) _pageFlipSelectedIndex = 0;
        OnPropertyChanged(nameof(PageFlipSelectedIndex));
    }

    private static void DeleteDirectoryContents(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return;

            foreach (var file in Directory.GetFiles(dir))
            {
                try { File.Delete(file); } catch { }
            }

            foreach (var sub in Directory.GetDirectories(dir))
            {
                try { Directory.Delete(sub, true); } catch { }
            }
        }
        catch { }
    }
}

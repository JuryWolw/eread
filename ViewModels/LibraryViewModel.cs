using System.Collections.ObjectModel;
using System.Windows.Input;
using EREAD.Helpers;
using EREAD.Models;
using EREAD.Services;
using EREAD.Views;

namespace EREAD.ViewModels;

public class LibraryViewModel : BindableObject
{
    private readonly LibraryStorageService _storage;
    private readonly EpubImportService _importer;

    private readonly SemaphoreSlim _loadGate = new(1, 1);

    private List<LibraryBook> _allBooks = new();

    public ObservableCollection<LibraryBook> Books { get; } = new();

    private string _status = "Готово.";
    public string Status
    {
        get => _status;
        set { _status = value; OnPropertyChanged(); }
    }

    // Сортировка
    public IList<string> SortOptions { get; } = new List<string>
    {
        "Последние",
        "Название",
        "Автор"
    };

    private const string SortPrefKey = "library_sort_mode";

    private string _selectedSortOption = "Последние";
    public string SelectedSortOption
    {
        get => _selectedSortOption;
        set
        {
            if (_selectedSortOption == value) return;
            _selectedSortOption = value;
            OnPropertyChanged();
            Preferences.Default.Set(SortPrefKey, _selectedSortOption);

            ApplySortAndRefresh();
        }
    }

    // --- Кнопки на главном экране ---
    public ICommand OpenSettingsCommand { get; }
    public ICommand ToggleThemeCommand { get; }

    // ✅ Глиф: ☀ / 🌙 / 🌓
    public string ThemeToggleGlyph
    {
        get
        {
            var raw = ThemeService.GetSavedThemeRaw()?.ToLowerInvariant() ?? "dark";

            if (raw == "system")
                return "🌓"; // как в системе

            // Показываем текущую (эффективную) тему
            return ThemeService.IsDark() ? "🌙" : "☀";
        }
    }

    public ICommand AddBookCommand { get; }
    public ICommand OpenBookCommand { get; }
    public ICommand DeleteBookCommand { get; }

    public LibraryViewModel(LibraryStorageService storage, EpubImportService importer)
    {
        _storage = storage;
        _importer = importer;

        AddBookCommand = new Command(async () => await AddBookAsync());
        OpenBookCommand = new Command<LibraryBook>(async (b) => await OpenBookAsync(b));
        DeleteBookCommand = new Command<LibraryBook>(async (b) => await DeleteBookAsync(b));

        OpenSettingsCommand = new Command(async () =>
        {
            try { await Shell.Current.GoToAsync(nameof(SettingsPage)); }
            catch { }
        });

        ToggleThemeCommand = new Command(() =>
        {
            var current = ThemeService.GetSavedThemeRaw();

            var next = current switch
            {
                "system" => "light",
                "light" => "dark",
                _ => "system"
            };

            ThemeService.ApplyTheme(next);

            OnPropertyChanged(nameof(ThemeToggleGlyph));
        });

        _selectedSortOption = Preferences.Default.Get(SortPrefKey, "Последние");

        // первая загрузка
        _ = ReloadAsync();
    }

    /// <summary>
    /// Перезагрузка библиотеки с диска (нужно, чтобы обновлялся прогресс после возврата из ридера).
    /// </summary>
    public async Task ReloadAsync()
    {
        await _loadGate.WaitAsync();
        try
        {
            Status = "Загружаю библиотеку…";
            _allBooks = await _storage.LoadAsync();

            ApplySortAndRefresh();
            Status = Books.Count == 0 ? "Библиотека пуста. Нажми + чтобы добавить EPUB." : "Готово.";

            // ✅ обновим иконку темы (на случай смены в Settings / System)
            OnPropertyChanged(nameof(ThemeToggleGlyph));
        }
        catch (Exception ex)
        {
            Status = "Ошибка загрузки: " + ex.Message;
        }
        finally
        {
            _loadGate.Release();
        }
    }

    private void ApplySortAndRefresh()
    {
        IEnumerable<LibraryBook> sorted = _allBooks;

        switch (SelectedSortOption)
        {
            case "Название":
                sorted = _allBooks.OrderBy(b => b.Title ?? "", StringComparer.CurrentCultureIgnoreCase);
                break;

            case "Автор":
                sorted = _allBooks.OrderBy(b => b.Author ?? "", StringComparer.CurrentCultureIgnoreCase)
                                  .ThenBy(b => b.Title ?? "", StringComparer.CurrentCultureIgnoreCase);
                break;

            case "Последние":
            default:
                sorted = _allBooks.OrderByDescending(b => b.LastOpenedUtc ?? DateTime.MinValue);
                break;
        }

        MainThread.BeginInvokeOnMainThread(() =>
        {
            Books.Clear();
            foreach (var b in sorted)
                Books.Add(b);
        });
    }

    private async Task AddBookAsync()
    {
        try
        {
            Status = "Открываю выбор файла…";

            FileResult? result = null;

            // ⚠️ КРИТИЧЕСКИ ВАЖНО: FilePicker должен вызываться с UI-thread
            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                result = await FilePicker.Default.PickAsync(new PickOptions
                {
                    PickerTitle = "Выберите EPUB файл",
                    FileTypes = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
                {
                    // Android SAF часто отдаёт epub как octet-stream
                    { DevicePlatform.Android, new[] { "application/epub+zip", "application/octet-stream" } },
                    { DevicePlatform.WinUI, new[] { ".epub" } },
                    { DevicePlatform.iOS, new[] { "org.idpf.epub-container" } },
                    { DevicePlatform.MacCatalyst, new[] { "org.idpf.epub-container" } },
                })
                });
            });

            if (result == null)
            {
                Status = "Выбор отменён.";
                return;
            }

            Status = "Импортирую книгу…";

            var newBook = await _importer.ImportAsync(result); // ← у тебя всё ок
            newBook.LastOpenedUtc = DateTime.UtcNow;

            _allBooks.Insert(0, newBook);
            await _storage.UpsertAsync(newBook);

            ApplySortAndRefresh();
            Status = "Книга добавлена.";
        }
        catch (Exception ex)
        {
            Status = "Ошибка импорта: " + ex.Message;
        }
    }

    private async Task OpenBookAsync(LibraryBook? book)
    {
        if (book == null) return;

        try
        {
            book.LastOpenedUtc = DateTime.UtcNow;
            await _storage.UpsertAsync(book);

            var idx = _allBooks.FindIndex(x => x.Id == book.Id);
            if (idx >= 0) _allBooks[idx] = book;

            ApplySortAndRefresh();

            // ✅ Передаём либо сохранённую страницу, либо стартовую главу (якори ch-{index})
            var bookId = Uri.EscapeDataString(book.Id);
            var startIndex = Math.Max(0, book.StartChapterIndex);

            // если LastPage ещё нет — не заставляем восстановление по странице
            var restorePage = book.LastPage >= 0 ? book.LastPage : -1;

            await Shell.Current.GoToAsync(
                $"{nameof(EREAD.Views.ReaderPage)}?bookId={bookId}&startIndex={startIndex}&restorePage={restorePage}"
            );
        }
        catch (Exception ex)
        {
            Status = "Ошибка открытия: " + ex.Message;
        }
    }

    private async Task DeleteBookAsync(LibraryBook? book)
    {
        if (book == null) return;

        try
        {
            var ok = await Shell.Current.DisplayAlertAsync(
                "Удалить книгу?",
                $"Удалить «{book.Title}» из библиотеки?\nФайлы книги будут удалены с устройства.",
                "Удалить",
                "Отмена");

            if (!ok) return;

            Status = "Удаляю…";

            await _storage.DeleteAsync(book.Id); // ✅ DeleteAsync

            try
            {
                if (!string.IsNullOrWhiteSpace(book.FolderPath) && Directory.Exists(book.FolderPath))
                    Directory.Delete(book.FolderPath, recursive: true);
            }
            catch
            {
                // ignore
            }

            _allBooks.RemoveAll(x => x.Id == book.Id);
            ApplySortAndRefresh();

            Status = "Удалено.";
        }
        catch (Exception ex)
        {
            Status = "Ошибка удаления: " + ex.Message;
        }
    }
}

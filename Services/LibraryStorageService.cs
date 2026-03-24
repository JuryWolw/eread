using System.Text.Json;
using EREAD.Models;

namespace EREAD.Services;

public class LibraryStorageService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private string GetLibraryPath()
    {
        var dir = Path.Combine(FileSystem.AppDataDirectory, "books");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "library.json");
    }

    public async Task<List<LibraryBook>> LoadAsync()
    {
        var path = GetLibraryPath();
        if (!File.Exists(path))
            return new List<LibraryBook>();

        var json = await File.ReadAllTextAsync(path);
        return JsonSerializer.Deserialize<List<LibraryBook>>(json, JsonOptions) ?? new List<LibraryBook>();
    }

    public async Task SaveAsync(List<LibraryBook> books)
    {
        var path = GetLibraryPath();
        var json = JsonSerializer.Serialize(books, JsonOptions);
        await File.WriteAllTextAsync(path, json);
    }

    public async Task UpsertAsync(LibraryBook book)
    {
        var list = await LoadAsync();
        var idx = list.FindIndex(x => x.Id == book.Id);

        if (idx >= 0) list[idx] = book;
        else list.Insert(0, book);

        await SaveAsync(list);
    }

    public async Task DeleteAsync(string bookId)
    {
        var list = await LoadAsync();
        list.RemoveAll(b => b.Id == bookId);
        await SaveAsync(list);
    }

    // ---------------------------
    // Доп. методы, нужные ридеру
    // ---------------------------

    public async Task<LibraryBook?> GetBookAsync(string bookId)
    {
        var list = await LoadAsync();
        return list.FirstOrDefault(b => b.Id == bookId);
    }

    public async Task SaveProgressAsync(string bookId, int lastPage, int? totalPages = null)
    {
        var list = await LoadAsync();
        var book = list.FirstOrDefault(b => b.Id == bookId);
        if (book == null) return;

        book.LastPage = lastPage;
        if (totalPages.HasValue)
            book.TotalPages = totalPages.Value;

        book.LastOpenedUtc = DateTime.UtcNow;

        await SaveAsync(list);
    }
}

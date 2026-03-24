namespace EREAD.Models;

public class LibraryBook
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Title { get; set; } = "Без названия";
    public string Author { get; set; } = "Неизвестный автор";

    // Папка книги: AppData/books/{id}
    public string FolderPath { get; set; } = "";

    // Локальный путь к обложке
    public string CoverPath { get; set; } = "";

    // Локальный путь к сгенерированному book.html
    public string BookHtmlPath { get; set; } = "";

    // На первое открытие
    public int StartChapterIndex { get; set; } = 0;

    // Прогресс
    public int LastPage { get; set; } = -1;     // 0-based
    public int TotalPages { get; set; } = -1;

    public DateTime? LastOpenedUtc { get; set; }

    public ImageSource CoverImage =>
        (!string.IsNullOrWhiteSpace(CoverPath) && File.Exists(CoverPath))
            ? ImageSource.FromFile(CoverPath)
            : "dotnet_bot.png"; // замени на свой placeholder если нужно

    public bool HasProgress => TotalPages > 0 && LastPage >= 0;

    public int ProgressPercent
    {
        get
        {
            if (!HasProgress) return 0;
            var p = (int)Math.Round(((LastPage + 1) * 100.0) / TotalPages);
            if (p < 0) p = 0;
            if (p > 100) p = 100;
            return p;
        }
    }

    public string ProgressPercentText => $"{ProgressPercent}%";
}

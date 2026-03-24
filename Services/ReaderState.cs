namespace EREAD.Services;

public static class ReaderState
{
    public static string EpubPath { get; set; } = "";
    public static string BookTitle { get; set; } = "EREAD";

    // Для первого открытия (поиск "реальной" главы)
    public static int StartIndex { get; set; } = 0;

    // Идентификатор книги для прогресса (ставим из Library при открытии)
    public static string BookId { get; set; } = "";

    // Текущее состояние чтения
    public static int CurrentPage { get; set; } = 0;
    public static int TotalPages { get; set; } = 1;

    // Событие, чтобы библиотека могла обновить плитку/процент
    public static event Action? ProgressChanged;

    public static void RaiseProgressChanged() => ProgressChanged?.Invoke();
}

namespace EREAD.Models;

public class ReaderFont
{
    public required string Id { get; init; }              // "inter", "lora" ...
    public required string DisplayName { get; init; }     // "Inter"
    public required string CssFamily { get; init; }       // "Inter" (для font-family в CSS)

    // Файлы внутри AppData/fonts/
    public required string RegularFileName { get; init; } // "Inter-Regular.otf"
    public string? BoldFileName { get; init; }            // optional

    // Для превью в MAUI UI (alias из ConfigureFonts)
    public required string PreviewFontAlias { get; init; } // "InterRegular"

    public bool IsSerif { get; init; }
}

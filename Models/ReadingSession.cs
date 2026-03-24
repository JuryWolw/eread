namespace EREAD.Models;

public class ReadingSession
{
    public string BookId { get; set; } = "";
    public string BookTitle { get; set; } = "";
    public string CoverPath { get; set; } = "";

    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }

    public int DurationSeconds { get; set; }

    public int DurationMinutes => (int)Math.Round(DurationSeconds / 60.0);
}

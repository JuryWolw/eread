using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace EREAD.Services;

public sealed class ReadingProgressService
{
    private const string Prefix = "eread.progress.";

    private sealed class Stored
    {
        public int Page { get; set; }
        public int Total { get; set; }
        public long UpdatedUnix { get; set; }
    }

    public static string MakeBookIdFromPath(string epubPath)
    {
        epubPath ??= "";
        var bytes = Encoding.UTF8.GetBytes(epubPath.Trim().ToLowerInvariant());
        var hash = SHA1.HashData(bytes);
        return Convert.ToHexString(hash);
    }

    private static string Key(string bookId) => Prefix + (bookId ?? "");

    public (int page, int total) Get(string bookId)
    {
        if (string.IsNullOrWhiteSpace(bookId))
            return (0, 1);

        var json = Preferences.Get(Key(bookId), "");
        if (string.IsNullOrWhiteSpace(json))
            return (0, 1);

        try
        {
            var s = JsonSerializer.Deserialize<Stored>(json);
            if (s == null) return (0, 1);
            var total = Math.Max(1, s.Total);
            var page = Math.Max(0, Math.Min(s.Page, total - 1));
            return (page, total);
        }
        catch
        {
            return (0, 1);
        }
    }

    public void Save(string bookId, int page, int total)
    {
        if (string.IsNullOrWhiteSpace(bookId))
            return;

        total = Math.Max(1, total);
        page = Math.Max(0, Math.Min(page, total - 1));

        var s = new Stored
        {
            Page = page,
            Total = total,
            UpdatedUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        };

        var json = JsonSerializer.Serialize(s);
        Preferences.Set(Key(bookId), json);
    }

    public int GetPercent(string bookId)
    {
        var (page, total) = Get(bookId);
        if (total <= 1) return 0;
        var pct = (int)Math.Round(page * 100.0 / (total - 1));
        return Math.Max(0, Math.Min(100, pct));
    }

    public void Delete(string bookId)
    {
        if (string.IsNullOrWhiteSpace(bookId))
            return;

        Preferences.Remove(Key(bookId));
    }
}

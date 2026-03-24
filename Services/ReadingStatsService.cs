using System.Text.Json;
using EREAD.Models;

namespace EREAD.Services;

public sealed class ReadingStatsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly object _gate = new();

    private readonly Dictionary<Guid, (string bookId, string title, string cover, DateTime startUtc)> _active
        = new();

    private string GetStatsDir()
    {
        var dir = Path.Combine(FileSystem.AppDataDirectory, "stats");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private string GetSessionsPath() => Path.Combine(GetStatsDir(), "reading_sessions.json");

    public Guid BeginSession(string bookId, string title, string coverPath)
    {
        if (string.IsNullOrWhiteSpace(bookId))
            return Guid.Empty;

        var id = Guid.NewGuid();
        var now = DateTime.UtcNow;

        lock (_gate)
        {
            _active[id] = (bookId, title ?? "", coverPath ?? "", now);
        }

        return id;
    }

    public async Task EndSessionAsync(Guid sessionId)
    {
        if (sessionId == Guid.Empty)
            return;

        (string bookId, string title, string cover, DateTime startUtc) st;

        lock (_gate)
        {
            if (!_active.TryGetValue(sessionId, out st))
                return;

            _active.Remove(sessionId);
        }

        var end = DateTime.UtcNow;
        var dur = end - st.startUtc;

        // фильтр шумов
        if (dur.TotalSeconds < 8)
            return;

        // верхняя защита (если что-то пошло не так)
        if (dur.TotalHours > 12)
            dur = TimeSpan.FromHours(12);

        var session = new ReadingSession
        {
            BookId = st.bookId,
            BookTitle = st.title,
            CoverPath = st.cover,
            StartUtc = st.startUtc,
            EndUtc = end,
            DurationSeconds = (int)Math.Round(dur.TotalSeconds)
        };

        try
        {
            var list = await LoadSessionsAsync();
            list.Add(session);
            await SaveSessionsAsync(list);
        }
        catch
        {
            // ignore
        }
    }

    public async Task<List<ReadingSession>> LoadSessionsAsync()
    {
        var path = GetSessionsPath();
        if (!File.Exists(path))
            return new List<ReadingSession>();

        var json = await File.ReadAllTextAsync(path);
        return JsonSerializer.Deserialize<List<ReadingSession>>(json, JsonOptions) ?? new List<ReadingSession>();
    }

    private async Task SaveSessionsAsync(List<ReadingSession> sessions)
    {
        var path = GetSessionsPath();
        var json = JsonSerializer.Serialize(sessions, JsonOptions);
        await File.WriteAllTextAsync(path, json);
    }

    public async Task PruneOlderThanAsync(DateTime utcCutoff)
    {
        try
        {
            var list = await LoadSessionsAsync();
            list = list.Where(s => s.EndUtc >= utcCutoff).ToList();
            await SaveSessionsAsync(list);
        }
        catch { }
    }
}

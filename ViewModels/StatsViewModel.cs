using System.Collections.ObjectModel;
using EREAD.Controls;
using EREAD.Models;
using EREAD.Services;

namespace EREAD.ViewModels;

public enum StatsPeriod
{
    Week,
    Month,
    Year
}

public sealed class StatsViewModel : BindableObject
{
    private readonly ReadingStatsService _stats;
    private readonly LibraryStorageService _library;

    public ObservableCollection<ChartBar> ChartBars { get; } = new();

    private StatsPeriod _period = StatsPeriod.Week;

    public Command<string> SetPeriodCommand { get; }

    public StatsViewModel(ReadingStatsService stats, LibraryStorageService library)
    {
        _stats = stats;
        _library = library;

        SetPeriodCommand = new Command<string>(p =>
        {
            if (Enum.TryParse<StatsPeriod>(p, out var period))
            {
                Period = period;
            }
        });
    }

    public StatsPeriod Period
    {
        get => _period;
        set
        {
            if (_period == value) return;
            _period = value;
            OnPropertyChanged();
            RefreshTabs();
            _ = ReloadAsync();
        }
    }

    // Big
    private string _bigValue = "0";
    public string BigValue { get => _bigValue; private set { _bigValue = value; OnPropertyChanged(); } }

    private string _bigValueCaption = "минут чтения";
    public string BigValueCaption { get => _bigValueCaption; private set { _bigValueCaption = value; OnPropertyChanged(); } }

    // Tiles
    private string _totalTimeValue = "0м";
    public string TotalTimeValue { get => _totalTimeValue; private set { _totalTimeValue = value; OnPropertyChanged(); } }

    private string _booksFinishedValue = "0";
    public string BooksFinishedValue { get => _booksFinishedValue; private set { _booksFinishedValue = value; OnPropertyChanged(); } }

    private string _avgPerDayValue = "0м";
    public string AvgPerDayValue { get => _avgPerDayValue; private set { _avgPerDayValue = value; OnPropertyChanged(); } }

    private string _streakValue = "0";
    public string StreakValue { get => _streakValue; private set { _streakValue = value; OnPropertyChanged(); } }

    // Chart title
    private string _chartTitle = "За неделю";
    public string ChartTitle { get => _chartTitle; private set { _chartTitle = value; OnPropertyChanged(); } }

    // Favorite book
    private string _favoriteBookCover = "dotnet_bot.png";
    public string FavoriteBookCover { get => _favoriteBookCover; private set { _favoriteBookCover = value; OnPropertyChanged(); } }

    private string _favoriteBookTitle = "—";
    public string FavoriteBookTitle { get => _favoriteBookTitle; private set { _favoriteBookTitle = value; OnPropertyChanged(); } }

    private string _favoriteBookMeta = "";
    public string FavoriteBookMeta { get => _favoriteBookMeta; private set { _favoriteBookMeta = value; OnPropertyChanged(); } }

    // Tabs colors
    public Color WeekTabBg { get; private set; } = Color.FromArgb("#1F1F1F");
    public Color MonthTabBg { get; private set; } = Color.FromArgb("#0F0F0F");
    public Color YearTabBg { get; private set; } = Color.FromArgb("#0F0F0F");

    public Color WeekTabText { get; private set; } = Color.FromArgb("#FFFFFF");
    public Color MonthTabText { get; private set; } = Color.FromArgb("#BDBDBD");
    public Color YearTabText { get; private set; } = Color.FromArgb("#BDBDBD");

    public async Task OnAppearingAsync()
    {
        RefreshTabs();
        await ReloadAsync();
    }

    private void RefreshTabs()
    {
        var selectedBg = Color.FromArgb("#1F1F1F");
        var normalBg = Color.FromArgb("#0F0F0F");
        var selectedText = Color.FromArgb("#FFFFFF");
        var normalText = Color.FromArgb("#BDBDBD");

        WeekTabBg = Period == StatsPeriod.Week ? selectedBg : normalBg;
        MonthTabBg = Period == StatsPeriod.Month ? selectedBg : normalBg;
        YearTabBg = Period == StatsPeriod.Year ? selectedBg : normalBg;

        WeekTabText = Period == StatsPeriod.Week ? selectedText : normalText;
        MonthTabText = Period == StatsPeriod.Month ? selectedText : normalText;
        YearTabText = Period == StatsPeriod.Year ? selectedText : normalText;

        OnPropertyChanged(nameof(WeekTabBg));
        OnPropertyChanged(nameof(MonthTabBg));
        OnPropertyChanged(nameof(YearTabBg));
        OnPropertyChanged(nameof(WeekTabText));
        OnPropertyChanged(nameof(MonthTabText));
        OnPropertyChanged(nameof(YearTabText));
    }

    private async Task ReloadAsync()
    {
        var now = DateTime.UtcNow;

        DateTime fromUtc;
        ChartBars.Clear();

        if (Period == StatsPeriod.Week)
        {
            fromUtc = now.AddDays(-6); // 7 дней включая сегодня
            ChartTitle = "За неделю";
        }
        else if (Period == StatsPeriod.Month)
        {
            fromUtc = now.AddDays(-29); // 30 дней
            ChartTitle = "За месяц";
        }
        else
        {
            fromUtc = now.AddDays(-365);
            ChartTitle = "За год";
        }

        var sessions = await _stats.LoadSessionsAsync();
        sessions = sessions.Where(s => s.EndUtc >= fromUtc && s.EndUtc <= now).ToList();

        // prune для скорости (храним до 2 лет)
        _ = _stats.PruneOlderThanAsync(now.AddDays(-730));

        // total minutes
        var totalSeconds = sessions.Sum(s => s.DurationSeconds);
        var totalMinutes = (int)Math.Round(totalSeconds / 60.0);

        BigValue = totalMinutes.ToString();
        BigValueCaption = "минут чтения";
        TotalTimeValue = FormatDuration(totalSeconds);

        // books read = distinct books with sessions
        var distinctBooks = sessions.Select(s => s.BookId).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().Count();
        BooksFinishedValue = distinctBooks.ToString();

        // avg per day
        int daysCount = Period switch
        {
            StatsPeriod.Week => 7,
            StatsPeriod.Month => 30,
            _ => 365
        };
        var avgSeconds = daysCount > 0 ? totalSeconds / daysCount : 0;
        AvgPerDayValue = FormatDuration(avgSeconds);

        // streak (последние подряд дни с >= 5 минут чтения)
        _streakValue = ComputeStreak(sessions, now).ToString();
        OnPropertyChanged(nameof(StreakValue));

        // favorite book
        await ComputeFavoriteAsync(sessions);

        // chart
        if (Period == StatsPeriod.Year)
            BuildYearChart(sessions, now);
        else
            BuildDailyChart(sessions, now, daysCount);
    }

    private async Task ComputeFavoriteAsync(List<ReadingSession> sessions)
    {
        if (sessions.Count == 0)
        {
            FavoriteBookTitle = "—";
            FavoriteBookMeta = "Нет чтения за период";
            FavoriteBookCover = "dotnet_bot.png";
            return;
        }

        var top = sessions
            .GroupBy(s => s.BookId)
            .Select(g => new { BookId = g.Key, Seconds = g.Sum(x => x.DurationSeconds), Last = g.Max(x => x.EndUtc) })
            .OrderByDescending(x => x.Seconds)
            .FirstOrDefault();

        if (top == null || string.IsNullOrWhiteSpace(top.BookId))
        {
            FavoriteBookTitle = "—";
            FavoriteBookMeta = "";
            FavoriteBookCover = "dotnet_bot.png";
            return;
        }

        // пытаемся взять из библиотеки (актуальный title/cover)
        try
        {
            var books = await _library.LoadAsync();
            var b = books.FirstOrDefault(x => x.Id == top.BookId);

            FavoriteBookTitle = b?.Title ?? sessions.FirstOrDefault(s => s.BookId == top.BookId)?.BookTitle ?? "Книга";
            FavoriteBookCover = (!string.IsNullOrWhiteSpace(b?.CoverPath) && File.Exists(b.CoverPath))
                ? b.CoverPath
                : (!string.IsNullOrWhiteSpace(sessions.FirstOrDefault(s => s.BookId == top.BookId)?.CoverPath) &&
                   File.Exists(sessions.First(s => s.BookId == top.BookId).CoverPath))
                    ? sessions.First(s => s.BookId == top.BookId).CoverPath
                    : "dotnet_bot.png";
        }
        catch
        {
            FavoriteBookTitle = sessions.FirstOrDefault(s => s.BookId == top.BookId)?.BookTitle ?? "Книга";
            FavoriteBookCover = "dotnet_bot.png";
        }

        FavoriteBookMeta = $"{FormatDuration(top.Seconds)} за период";
    }

    private void BuildDailyChart(List<ReadingSession> sessions, DateTime nowUtc, int days)
    {
        // делаем список "день -> минуты"
        var map = sessions
            .GroupBy(s => s.EndUtc.Date)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.DurationSeconds) / 60.0);

        for (int i = days - 1; i >= 0; i--)
        {
            var d = nowUtc.Date.AddDays(-i);
            map.TryGetValue(d, out var mins);

            var label = Period == StatsPeriod.Week
                ? d.ToString("dd.MM")
                : d.ToString("dd");

            ChartBars.Add(new ChartBar { Label = label, Value = Math.Round(mins, 1) });
        }
    }

    private void BuildYearChart(List<ReadingSession> sessions, DateTime nowUtc)
    {
        // месяцы: 12 столбцов
        var start = new DateTime(nowUtc.Year, nowUtc.Month, 1).AddMonths(-11);

        var map = sessions
            .GroupBy(s => new { s.EndUtc.Year, s.EndUtc.Month })
            .ToDictionary(g => (g.Key.Year, g.Key.Month), g => g.Sum(x => x.DurationSeconds) / 60.0);

        for (int i = 0; i < 12; i++)
        {
            var m = start.AddMonths(i);
            map.TryGetValue((m.Year, m.Month), out var mins);

            ChartBars.Add(new ChartBar
            {
                Label = m.ToString("MM"),
                Value = Math.Round(mins, 1)
            });
        }
    }

    private static int ComputeStreak(List<ReadingSession> sessions, DateTime nowUtc)
    {
        // считаем подряд дни, начиная с сегодня, где было >= 5 минут
        var dayMinutes = sessions
            .GroupBy(s => s.EndUtc.Date)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.DurationSeconds) / 60.0);

        int streak = 0;
        for (int i = 0; i < 400; i++)
        {
            var d = nowUtc.Date.AddDays(-i);
            dayMinutes.TryGetValue(d, out var mins);

            if (mins >= 5)
                streak++;
            else
                break;
        }
        return streak;
    }

    private static string FormatDuration(double seconds)
    {
        if (seconds < 0) seconds = 0;

        var ts = TimeSpan.FromSeconds(seconds);
        if (ts.TotalHours >= 1)
            return $"{(int)ts.TotalHours}ч {ts.Minutes:D2}м";

        return $"{ts.Minutes}м";
    }
}

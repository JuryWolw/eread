using System.Collections.ObjectModel;
using System.Windows.Input;
using Microsoft.Maui.ApplicationModel;

namespace EREAD.Views;

public partial class AccentPickerPage : ContentPage
{
    public record AccentColorOption(string Hex, string Name)
    {
        public Color Color => Color.FromArgb(Hex);
    }

    private readonly TaskCompletionSource<string?> _tcs = new();

    public ObservableCollection<AccentColorOption> BaseColors { get; } = new();
    public ObservableCollection<AccentColorOption> AllColors { get; } = new();

    public ICommand PickColorCommand { get; }

    public AccentPickerPage(string? currentHex = null)
    {
        InitializeComponent();

        PickColorCommand = new Command<string>(hex =>
        {
            _tcs.TrySetResult(hex);
            _ = CloseAsync();
        });

        BuildPalette();
        BindingContext = this;
    }

    // ✅ НАДЁЖНО: открытие через Window.Page.Navigation на UI-потоке
    public static async Task<string?> PickAsync(string? currentHex = null)
    {
        var page = new AccentPickerPage(currentHex);

        await MainThread.InvokeOnMainThreadAsync(async () =>
        {
            var nav = Application.Current?.Windows.FirstOrDefault()?.Page?.Navigation;
            if (nav == null)
                throw new InvalidOperationException("Navigation is null (Window/Page not ready).");

            await nav.PushModalAsync(new NavigationPage(page));
        });

        return await page._tcs.Task;
    }

    private void BuildPalette()
    {
        var base8 = new[]
        {
            ("#512BD4", "Фиолетовый"),
            ("#0A84FF", "Синий"),
            ("#34C759", "Зелёный"),
            ("#FF9500", "Оранжевый"),
            ("#FF2D55", "Розовый"),
            ("#FF3B30", "Красный"),
            ("#00C7BE", "Бирюзовый"),
            ("#8E8E93", "Серый"),
        };

        BaseColors.Clear();
        foreach (var (hex, name) in base8)
            BaseColors.Add(new AccentColorOption(hex, name));

        var all = new[]
        {
            "#512BD4","#7A5CFF","#5E5CE6","#AF52DE","#BF5AF2","#9B5DE5",
            "#0A84FF","#007AFF","#5AC8FA","#64D2FF","#1B7FFF","#2D7FF9",
            "#34C759","#30D158","#00C853","#2ECC71","#22C55E","#16A34A",
            "#FF9500","#FF9F0A","#FFB020","#F59E0B","#FB8C00","#FF6D00",
            "#FF2D55","#FF375F","#FF5E5E","#F43F5E","#EC4899","#D946EF",
            "#FF3B30","#D70015","#E53935","#EF4444","#DC2626","#B91C1C",
            "#00C7BE","#32D7C6","#2DD4BF","#14B8A6","#06B6D4","#0891B2",
            "#8E8E93","#A1A1AA","#71717A","#52525B","#3F3F46","#27272A",
        };

        AllColors.Clear();
        foreach (var hex in all.Distinct(StringComparer.OrdinalIgnoreCase))
            AllColors.Add(new AccentColorOption(hex, hex));
    }

    private async void OnCancelClicked(object sender, EventArgs e)
    {
        _tcs.TrySetResult(null);
        await CloseAsync();
    }

    private async void OnResetClicked(object sender, EventArgs e)
    {
        _tcs.TrySetResult("default");
        await CloseAsync();
    }

    private async Task CloseAsync()
    {
        try
        {
            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                var nav = Application.Current?.Windows.FirstOrDefault()?.Page?.Navigation;
                if (nav != null)
                    await nav.PopModalAsync();
            });
        }
        catch
        {
            // ignore
        }
    }
}

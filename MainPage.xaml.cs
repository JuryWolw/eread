using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using EREAD.Views;

namespace EREAD;

public partial class MainPage : ContentPage
{
    private int _index = 1;

    private bool _isPanning;
    private double _w;

    private readonly ContentPage _statsPage;
    private readonly ContentPage _libraryPage;
    private readonly ContentPage _settingsPage;

    public MainPage(StatsPage stats, LibraryPage library, SettingsPage settings)
    {
        InitializeComponent();

        _statsPage = stats;
        _libraryPage = library;
        _settingsPage = settings;

        HostLeft.Content = WrapPageContent(_statsPage);
        HostCenter.Content = WrapPageContent(_libraryPage);
        HostRight.Content = WrapPageContent(_settingsPage);

        Stage.SizeChanged += (_, __) =>
        {
            _w = Stage.Width;
            if (_w > 0)
                LayoutHostsInstant();
        };

        if (Application.Current != null)
            Application.Current.RequestedThemeChanged += OnRequestedThemeChanged;

        _ = ApplyDockSelectionAsync(_index, animate: false);
    }

    public MainPage() : this(
        ServiceHelper.GetRequiredService<StatsPage>(),
        ServiceHelper.GetRequiredService<LibraryPage>(),
        ServiceHelper.GetRequiredService<SettingsPage>())
    { }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        if (Application.Current != null)
            Application.Current.RequestedThemeChanged -= OnRequestedThemeChanged;
    }

    private void OnRequestedThemeChanged(object? sender, AppThemeChangedEventArgs e)
    {
        // Обновляем выделение, чтобы в светлой теме док-бар не «терялся»
        _ = ApplyDockSelectionAsync(_index, animate: false);
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        Dispatcher.Dispatch(() =>
        {
            _w = Stage.Width;
            if (_w > 0)
                LayoutHostsInstant();
        });
    }

    private static View WrapPageContent(ContentPage page)
    {
        var content = page.Content ?? new Grid();

        return new ContentPresenter
        {
            Content = content,
            BindingContext = page.BindingContext
        };
    }

    private void LayoutHostsInstant()
    {
        if (_w <= 0) return;

        HostLeft.TranslationX = (-_index) * _w;
        HostCenter.TranslationX = (1 - _index) * _w;
        HostRight.TranslationX = (2 - _index) * _w;
    }

    // Быстро и приятно
    private Task AnimateHostsToIndex(int idx)
    {
        if (_w <= 0) return Task.CompletedTask;

        const uint duration = 170;
        var easing = Easing.CubicOut;

        return Task.WhenAll(
            HostLeft.TranslateToAsync((-idx) * _w, 0, duration, easing),
            HostCenter.TranslateToAsync((1 - idx) * _w, 0, duration, easing),
            HostRight.TranslateToAsync((2 - idx) * _w, 0, duration, easing)
        );
    }

    private async Task AnimateToIndex(int newIndex)
    {
        if (_w <= 0) return;
        if (newIndex < 0 || newIndex > 2) return;
        if (newIndex == _index) return;

        _index = newIndex;

        await AnimateHostsToIndex(_index);
        await ApplyDockSelectionAsync(_index, animate: true);
    }

    private async Task ApplyDockSelectionAsync(int idx, bool animate)
    {
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;

        // В светлой теме делаем чуть более заметным контур/заливку
        Brush BgSelected = isDark ? Color.FromArgb("#28FFFFFF") : Color.FromArgb("#D9FFFFFF");
        Brush BgIdle = isDark ? Color.FromArgb("#12FFFFFF") : Color.FromArgb("#99FFFFFF");

        Brush StrokeSelected = isDark ? Color.FromArgb("#38FFFFFF") : Color.FromArgb("#33000000");
        Brush StrokeIdle = isDark ? Color.FromArgb("#20FFFFFF") : Color.FromArgb("#22000000");

        var targets = new[]
        {
            (BtnStats, idx == 0),
            (BtnLibrary, idx == 1),
            (BtnSettings, idx == 2),
        };

        foreach (var (border, selected) in targets)
        {
            var scale = selected ? 1.12 : 1.0;
            var opacity = selected ? 1.0 : 0.86;

            var bg = selected ? BgSelected : BgIdle;
            var stroke = selected ? StrokeSelected : StrokeIdle;

            if (!animate)
            {
                border.Scale = scale;
                border.Opacity = opacity;
                border.Background = bg;
                border.Stroke = stroke;
                continue;
            }

            // “пружинка” (быстро и мягко)
            await Task.WhenAll(
                border.ScaleToAsync(scale, 120, Easing.SpringOut),
                border.FadeToAsync(opacity, 110, Easing.CubicOut)
            );

            border.Background = bg;
            border.Stroke = stroke;
        }
    }

    private void OnStatsTapped(object? sender, TappedEventArgs e) => _ = AnimateToIndex(0);
    private void OnLibraryTapped(object? sender, TappedEventArgs e) => _ = AnimateToIndex(1);
    private void OnSettingsTapped(object? sender, TappedEventArgs e) => _ = AnimateToIndex(2);

    private void Dock_PanUpdated(object? sender, PanUpdatedEventArgs e) => HandlePan(e);
    private void Stage_PanUpdated(object? sender, PanUpdatedEventArgs e) => HandlePan(e);

    private void HandlePan(PanUpdatedEventArgs e)
    {
        if (_w <= 0) return;

        switch (e.StatusType)
        {
            case GestureStatus.Started:
                _isPanning = true;
                break;

            case GestureStatus.Running:
                if (!_isPanning) return;
                var dx = e.TotalX;

                // “приклеиваем” к краям
                if ((_index == 0 && dx > 0) || (_index == 2 && dx < 0))
                    dx *= 0.25;

                HostLeft.TranslationX = (-_index) * _w + dx;
                HostCenter.TranslationX = (1 - _index) * _w + dx;
                HostRight.TranslationX = (2 - _index) * _w + dx;
                break;

            case GestureStatus.Canceled:
            case GestureStatus.Completed:
                if (!_isPanning) return;
                _isPanning = false;

                var total = e.TotalX;
                var threshold = _w * 0.18;

                if (total < -threshold)
                    _ = AnimateToIndex(Math.Min(2, _index + 1));
                else if (total > threshold)
                    _ = AnimateToIndex(Math.Max(0, _index - 1));
                else
                    _ = AnimateHostsToIndex(_index);

                break;
        }
    }
}

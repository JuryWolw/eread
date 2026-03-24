using EREAD.Models;
using EREAD.ViewModels;
using EREAD.Services;
using EREAD.Helpers;

namespace EREAD.Views;

public partial class ReaderPage : ContentPage
{
    private ReaderViewModel Vm => (ReaderViewModel)BindingContext;

    private readonly ReadingStatsService _readingStats;
    private Guid _activeReadingSessionId = Guid.Empty;

    private bool _uiHidden = false;

    private double _sheetMin = 140;
    private double _sheetMax = 560;
    private double _sheetCurrentHeight = 140;

    private double _panStartHeight = 140;

    // ultra-smooth drag + inertia
    private long _lastPanTicks = 0;
    private double _lastPanTotalY = 0;
    private double _panVelocityPxPerSec = 0;
    private bool _inertiaRunning = false;

    // чем меньше — тем “вязче” и плавнее (0.18–0.28 sweet spot)
    private const double DragSmooth = 0.22;
    private double _smoothHeight = 140;

    private bool _fontDropdownOpen = false;

#if ANDROID
    private Android.Views.View? _decorView;
    private AndroidX.Core.View.WindowInsetsControllerCompat? _insetsController;
#endif

    public ReaderPage(ReaderViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;

        _readingStats = ServiceHelper.GetRequiredService<ReadingStatsService>();

        ReaderWebView.Navigating += OnWebViewNavigating;
        ReaderWebView.Navigated += OnWebViewNavigated;

        var pan = new PanGestureRecognizer();
        pan.PanUpdated += OnSheetHandlePanUpdated;
        SheetHandle.GestureRecognizers.Add(pan);

        if (Application.Current != null)
            Application.Current.RequestedThemeChanged += OnRequestedThemeChanged;
    }

    public ReaderPage() : this(ServiceHelper.GetRequiredService<ReaderViewModel>()) { }

    protected override bool OnBackButtonPressed()
    {
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            try
            {
                if (!_uiHidden && BottomSheet.IsVisible)
                {
                    await HideSheetCompletelyAsync();
                    return;
                }

                await Shell.Current.GoToAsync("..");
            }
            catch { }
        });

        return true;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        try { Shell.SetNavBarIsVisible(this, false); } catch { }

        Vm.ApplyThemeDefaultsIfNeeded();

        // стартуем в фуллскрине как раньше
        await HideChromeSmoothAsync(firstTime: true);

        await Vm.EnsureFontsInstalledAsync();
        await Vm.LoadAsync();

        Vm.NavigateToChapterRequested += OnNavigateToChapter;

        try
        {
            if (Vm.CurrentBookId != null)
            {
                _activeReadingSessionId = _readingStats.BeginSession(
                    Vm.CurrentBookId,
                    Vm.BookTitle,
                    Vm.CurrentCoverPath ?? "");
            }
        }
        catch { }

        InitBottomSheetBounds();
        SetSheetHeight(_sheetMin);
        BottomSheet.TranslationY = 0;

        CloseFontDropdown();

        _ = SetOverlayEffectsAsync(enabled: false, immediate: true);
    }

    protected override async void OnDisappearing()
    {
        base.OnDisappearing();

        Vm.NavigateToChapterRequested -= OnNavigateToChapter;

        _ = SetOverlayEffectsAsync(enabled: false, immediate: true);

        try
        {
            if (_activeReadingSessionId != Guid.Empty)
                await _readingStats.EndSessionAsync(_activeReadingSessionId);
        }
        catch { }

        try
        {
            await Vm.SaveProgressNowAsync();
        }
        catch { }
    }

    private async void OnWebViewNavigated(object? sender, WebNavigatedEventArgs e)
    {
        try
        {
            await Vm.ApplyAllReaderStylesAsync(ReaderWebView);

            if (!_uiHidden)
                await Vm.RestorePositionAsync(ReaderWebView);
        }
        catch { }
    }

    private void OnWebViewNavigating(object? sender, WebNavigatingEventArgs e)
    {
        var url = e.Url;
        if (string.IsNullOrWhiteSpace(url)) return;

        if (url.StartsWith("eread://", StringComparison.OrdinalIgnoreCase))
        {
            e.Cancel = true;

            try
            {
                var uri = new Uri(url);
                var cmd = (uri.Host ?? "").ToLowerInvariant();

                if (cmd == "toggleui")
                {
                    _ = ToggleChromeAsync();
                    return;
                }

                if (cmd == "progress")
                {
                    var q = ParseQuery(uri.Query);

                    if (q.TryGetValue("page", out var pageStr) && int.TryParse(pageStr, out var page))
                    {
                        var total = 0;
                        if (q.TryGetValue("total", out var totalStr))
                            int.TryParse(totalStr, out total);

                        _ = Vm.OnProgressAsync(page, total);
                    }
                    return;
                }
            }
            catch { }

            return;
        }
    }

    private async Task SetOverlayEffectsAsync(bool enabled, bool immediate)
    {
        try
        {
            if (enabled)
            {
                SheetScrim.IsVisible = true;
                if (immediate)
                    SheetScrim.Opacity = 1;
                else
                    await SheetScrim.FadeToAsync(1, 140);
            }
            else
            {
                if (immediate)
                {
                    SheetScrim.Opacity = 0;
                    SheetScrim.IsVisible = false;
                }
                else
                {
                    await SheetScrim.FadeToAsync(0, 120);
                    SheetScrim.IsVisible = false;
                }
            }
        }
        catch { }

#if ANDROID
        SetAndroidBlur(enabled ? 32 : 0);
#endif
    }

#if ANDROID
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Interoperability",
        "CA1416:Validate platform compatibility",
        Justification = "Android-only (project targets net10.0-android), guarded by #if ANDROID and runtime SDK check.")]
    private static void SetAndroidBlur(int radius)
    {
        try
        {
            if (Android.OS.Build.VERSION.SdkInt >= Android.OS.BuildVersionCodes.S)
            {
                var win = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity?.Window;
                win?.SetBackgroundBlurRadius(radius);
            }
        }
        catch { }
    }
#endif

    private async Task ToggleChromeAsync()
    {
        if (_uiHidden)
            await ShowChromeSmoothAsync(firstTime: false);
        else
            await HideChromeSmoothAsync(firstTime: false);
    }

    private async Task HideChromeSmoothAsync(bool firstTime)
    {
        if (_uiHidden) return;
        _uiHidden = true;

        BottomSheet.IsVisible = false;
        CloseFontDropdown();

        await SetOverlayEffectsAsync(enabled: false, immediate: firstTime);

        TopBar.IsVisible = true;
        await TopBar.FadeToAsync(0, firstTime ? 1u : 160);
        TopBar.IsVisible = false;

        await HideSystemBarsAsync();
    }

    private async Task ShowChromeSmoothAsync(bool firstTime)
    {
        if (!_uiHidden) return;
        _uiHidden = false;

        TopBar.IsVisible = true;
        TopBar.Opacity = 0;
        await TopBar.FadeToAsync(1, firstTime ? 1u : 160);

        if (!BottomSheet.IsVisible)
        {
            BottomSheet.IsVisible = true;
            BottomSheet.TranslationY = 0;
            SetSheetHeight(_sheetMin);
        }

        await SetOverlayEffectsAsync(enabled: true, immediate: firstTime);
        await ShowSystemBarsAsync();
    }

    private async Task HideSystemBarsAsync()
    {
#if ANDROID
        try
        {
            SetupInsets();
            _insetsController?.Hide(AndroidX.Core.View.WindowInsetsCompat.Type.SystemBars());
        }
        catch { }
#endif
        await Task.CompletedTask;
    }

    private async Task ShowSystemBarsAsync()
    {
#if ANDROID
        try
        {
            SetupInsets();
            _insetsController?.Show(AndroidX.Core.View.WindowInsetsCompat.Type.SystemBars());
        }
        catch { }
#endif
        await Task.CompletedTask;
    }

#if ANDROID
    private void SetupInsets()
    {
        try
        {
            var activity = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity;
            if (activity == null) return;

            var window = activity.Window;
            if (window == null) return;

            _decorView = window.DecorView;
            if (_decorView == null) return;

            _insetsController = AndroidX.Core.View.WindowCompat.GetInsetsController(window, _decorView);
            if (_insetsController != null)
            {
                _insetsController.SystemBarsBehavior =
                    AndroidX.Core.View.WindowInsetsControllerCompat.BehaviorShowTransientBarsBySwipe;
            }
        }
        catch { }
    }
#endif

    private async void OnRequestedThemeChanged(object? sender, AppThemeChangedEventArgs e)
    {
        try
        {
            Vm.ApplyThemeDefaultsIfNeeded();
            await Vm.ApplyAllReaderStylesAsync(ReaderWebView);
        }
        catch { }
    }

    private void OnBackClicked(object? sender, EventArgs e)
    {
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            try { await Shell.Current.GoToAsync(".."); } catch { }
        });
    }

    private async void OnDotsClicked(object? sender, EventArgs e)
    {
        if (_uiHidden) return;

        if (BottomSheet.IsVisible)
            await HideSheetCompletelyAsync();
        else
            await ShowSheetAsync();
    }

    private async Task ShowSheetAsync()
    {
        InitBottomSheetBounds();

        BottomSheet.IsVisible = true;
        BottomSheet.TranslationY = 0;
        CloseFontDropdown();

        await SetOverlayEffectsAsync(enabled: true, immediate: false);

        var target = Math.Max(_sheetMin, Math.Min(_sheetMax, GetAvailableReaderHeight() * 0.65));
        await AnimateSheetToAsync(target);

        try { await Vm.ApplyAllReaderStylesAsync(ReaderWebView); } catch { }
    }

    private async Task HideSheetCompletelyAsync()
    {
        CloseFontDropdown();

        try { await AnimateSheetToAsync(_sheetMin); } catch { }

        BottomSheet.IsVisible = false;
        BottomSheet.TranslationY = 0;

        await SetOverlayEffectsAsync(enabled: false, immediate: false);
    }

    // размер шрифта “цифрами”
    private async void OnFontSizeOptionChanged(object? sender, SelectionChangedEventArgs e)
    {
        try
        {
            if (e.CurrentSelection == null || e.CurrentSelection.Count == 0) return;
            if (e.CurrentSelection[0] is not int size) return;

            await Vm.SetFontSizeAsync(size, ReaderWebView);

            if (FontSizeList != null)
                FontSizeList.SelectedItem = null;
        }
        catch { }
    }

    // ✅ Ultra-smooth drag + inertia (без привязки/снапа)
    private void OnSheetHandlePanUpdated(object? sender, PanUpdatedEventArgs e)
    {
        if (!BottomSheet.IsVisible) return;

        switch (e.StatusType)
        {
            case GestureStatus.Started:
                _inertiaRunning = false;
                _panStartHeight = _sheetCurrentHeight;
                _smoothHeight = _sheetCurrentHeight;

                _lastPanTicks = DateTime.UtcNow.Ticks;
                _lastPanTotalY = 0;
                _panVelocityPxPerSec = 0;
                break;

            case GestureStatus.Running:
                {
                    var nowTicks = DateTime.UtcNow.Ticks;
                    var dt = (nowTicks - _lastPanTicks) / (double)TimeSpan.TicksPerSecond;
                    if (dt <= 0) dt = 1.0 / 120.0;

                    var dy = e.TotalY;
                    var target = _panStartHeight - dy;
                    target = Math.Max(_sheetMin, Math.Min(_sheetMax, target));

                    var alpha = 1 - Math.Pow(1 - DragSmooth, dt * 60.0);
                    _smoothHeight = _smoothHeight + (target - _smoothHeight) * alpha;

                    SetSheetHeight(_smoothHeight);
                    BottomSheet.TranslationY = 0;

                    var deltaY = dy - _lastPanTotalY;
                    _panVelocityPxPerSec = (deltaY / dt);

                    _lastPanTotalY = dy;
                    _lastPanTicks = nowTicks;

                    // жест “быстро вниз на минимуме” — закрыть
                    if (_sheetCurrentHeight <= _sheetMin + 6 && _panVelocityPxPerSec > 1400)
                        _ = MainThread.InvokeOnMainThreadAsync(async () => await HideSheetCompletelyAsync());

                    break;
                }

            case GestureStatus.Canceled:
            case GestureStatus.Completed:
                _ = StartSheetInertiaAsync(_panVelocityPxPerSec);
                break;
        }
    }

    private Task StartSheetInertiaAsync(double velocityPxPerSec)
    {
        var initialVelH = -velocityPxPerSec;
        initialVelH = Math.Max(-4500, Math.Min(4500, initialVelH));

        if (Math.Abs(initialVelH) < 80)
        {
            if (_sheetCurrentHeight < _sheetMin) return AnimateSheetToAsync(_sheetMin);
            if (_sheetCurrentHeight > _sheetMax) return AnimateSheetToAsync(_sheetMax);
            return Task.CompletedTask;
        }

        if (_inertiaRunning) return Task.CompletedTask;
        _inertiaRunning = true;

        var tcs = new TaskCompletionSource();
        var lastTicks = DateTime.UtcNow.Ticks;

        const double decel = 5200.0;
        const double spring = 1400.0;

        var vel = initialVelH;

        var anim = new Animation(_ =>
        {
            if (!_inertiaRunning) return;

            var now = DateTime.UtcNow.Ticks;
            var dt = (now - lastTicks) / (double)TimeSpan.TicksPerSecond;
            if (dt <= 0) dt = 1.0 / 120.0;
            if (dt > 0.05) dt = 0.05;

            lastTicks = now;

            var sign = Math.Sign(vel);
            var dv = decel * dt;
            vel = vel - sign * dv;
            if (Math.Sign(vel) != sign) vel = 0;

            var h = _sheetCurrentHeight + vel * dt;

            if (h < _sheetMin)
            {
                var over = _sheetMin - h;
                vel += spring * over * dt;
                h = _sheetMin - over * 0.35;
            }
            else if (h > _sheetMax)
            {
                var over = h - _sheetMax;
                vel -= spring * over * dt;
                h = _sheetMax + over * 0.35;
            }

            SetSheetHeight(Math.Max(_sheetMin, Math.Min(_sheetMax, h)));
            BottomSheet.TranslationY = 0;

            if (vel == 0 && _sheetCurrentHeight >= _sheetMin && _sheetCurrentHeight <= _sheetMax)
                _inertiaRunning = false;
        });

        anim.Commit(this, "sheetInertia", 16, 420, finished: (v, cancelled) =>
        {
            _inertiaRunning = false;
            tcs.TrySetResult();
        });

        return tcs.Task;
    }

    private Task AnimateSheetToAsync(double targetHeight)
    {
        targetHeight = Math.Max(_sheetMin, Math.Min(_sheetMax, targetHeight));

        var tcs = new TaskCompletionSource();

        var start = _sheetCurrentHeight;
        var delta = targetHeight - start;

        var anim = new Animation(v =>
        {
            var h = start + delta * v;
            SetSheetHeight(h);
            BottomSheet.TranslationY = 0;
        }, 0, 1, Easing.CubicOut);

        anim.Commit(this, "sheetSnap", 16, 170, finished: (v, cancelled) =>
        {
            try
            {
                SetSheetHeight(targetHeight);
                BottomSheet.TranslationY = 0;
            }
            catch { }

            tcs.TrySetResult();
        });

        return tcs.Task;
    }

    private void OnNavigateToChapter(int chapterIndex)
    {
        _ = MainThread.InvokeOnMainThreadAsync(async () =>
        {
            try
            {
                await HideSheetCompletelyAsync();

                var js = $@"(function(){{ try{{ if(window.EREAD && window.EREAD.goToAnchor) window.EREAD.goToAnchor('ch-{chapterIndex}'); }}catch(e){{}} }})();";
                await ReaderWebView.EvaluateJavaScriptAsync(js);
            }
            catch { }
        });
    }

    private void InitBottomSheetBounds()
    {
        var h = GetAvailableReaderHeight();
        if (h <= 0) return;

        _sheetMin = 160;
        _sheetMax = Math.Max(340, h * 0.85);
    }

    private void SetSheetHeight(double h)
    {
        _sheetCurrentHeight = h;
        BottomSheet.HeightRequest = h;
    }

    private double GetAvailableReaderHeight()
    {
        try
        {
            var h = this.Height;
            if (h <= 0) return 0;
            return h;
        }
        catch { return 0; }
    }

    private void CloseFontDropdown()
    {
        try
        {
            FontDropdown.IsVisible = false;
            _fontDropdownOpen = false;
        }
        catch { }
    }

    // ===== Design handlers =====
    private async void OnBgWhiteClicked(object? sender, EventArgs e) => await Vm.SetBackgroundAsync("#FFFFFF", ReaderWebView);
    private async void OnBgBlackClicked(object? sender, EventArgs e) => await Vm.SetBackgroundAsync("#000000", ReaderWebView);
    private async void OnBgDarkClicked(object? sender, EventArgs e) => await Vm.SetBackgroundAsync("#121212", ReaderWebView);
    private async void OnBgSepiaClicked(object? sender, EventArgs e) => await Vm.SetBackgroundAsync("#F7F3E9", ReaderWebView);

    private async void OnTextWhiteClicked(object? sender, EventArgs e) => await Vm.SetTextColorAsync("#FFFFFF", ReaderWebView);
    private async void OnTextSoftWhiteClicked(object? sender, EventArgs e) => await Vm.SetTextColorAsync("#EDEDED", ReaderWebView);
    private async void OnTextBlackClicked(object? sender, EventArgs e) => await Vm.SetTextColorAsync("#000000", ReaderWebView);
    private async void OnTextDarkClicked(object? sender, EventArgs e) => await Vm.SetTextColorAsync("#2B2B2B", ReaderWebView);

    private void OnFontDropdownClicked(object? sender, EventArgs e)
    {
        _fontDropdownOpen = !_fontDropdownOpen;
        FontDropdown.IsVisible = _fontDropdownOpen;
    }

    private async void OnFontSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        try
        {
            if (e.CurrentSelection == null || e.CurrentSelection.Count == 0) return;
            if (e.CurrentSelection[0] is not ReaderFont font) return;

            _fontDropdownOpen = false;
            FontDropdown.IsVisible = false;

            await Vm.SetFontAsync(font.Id, ReaderWebView);
        }
        catch { }
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(query)) return dict;
        query = query.TrimStart('?');

        foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('=', 2);
            var k = Uri.UnescapeDataString(kv[0]);
            var v = kv.Length > 1 ? Uri.UnescapeDataString(kv[1]) : "";
            dict[k] = v;
        }

        return dict;
    }
}

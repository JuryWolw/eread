using EREAD.Helpers;

namespace EREAD;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();

        ThemeService.ApplySavedTheme();

        // ✅ если выбрано "как в системе" — реагируем на смену темы ОС
        RequestedThemeChanged += (_, __) =>
        {
            if (ThemeService.IsSystem())
                ThemeService.ApplyTheme("system");
        };
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        return new Window(new AppShell());
    }
}

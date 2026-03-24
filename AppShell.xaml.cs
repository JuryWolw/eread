using EREAD.Views;

namespace EREAD;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();

        // ВАЖНО:
        // Routes нужны, чтобы существующая навигация по Shell (Reader/Settings/и т.д.) работала.
        Routing.RegisterRoute(nameof(ReaderPage), typeof(ReaderPage));
        Routing.RegisterRoute(nameof(SettingsPage), typeof(SettingsPage));
        Routing.RegisterRoute(nameof(StatsPage), typeof(StatsPage));
        Routing.RegisterRoute(nameof(LibraryPage), typeof(LibraryPage));

        // Если у тебя есть AccentPickerPage и она реально используется — оставь:
        Routing.RegisterRoute(nameof(AccentPickerPage), typeof(AccentPickerPage));
    }
}

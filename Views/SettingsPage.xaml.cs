using EREAD.ViewModels;

namespace EREAD.Views;

public partial class SettingsPage : ContentPage
{
    private readonly SettingsViewModel _vm;

    public SettingsPage(SettingsViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = _vm;
    }

    // fallback, если страница создана не через DI
    public SettingsPage() : this(ServiceHelper.GetRequiredService<SettingsViewModel>())
    {
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _vm.Refresh();
    }
}

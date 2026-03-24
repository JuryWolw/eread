using EREAD.ViewModels;

namespace EREAD.Views;

public partial class StatsPage : ContentPage
{
    private StatsViewModel Vm => (StatsViewModel)BindingContext;

    public StatsPage(StatsViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await Vm.OnAppearingAsync();
    }
}

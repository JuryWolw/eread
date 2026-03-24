using EREAD.ViewModels;

namespace EREAD.Views;

public partial class LibraryPage : ContentPage
{
    private readonly LibraryViewModel _vm;

    public LibraryPage(LibraryViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = _vm;
    }

    // Fallback (когда Shell/DataTemplate создаёт через Activator)
    public LibraryPage() : this(ServiceHelper.GetRequiredService<LibraryViewModel>())
    {
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        // ✅ после возврата из ReaderPage перечитываем библиотеку,
        // чтобы прогресс обновился сразу.
        await _vm.ReloadAsync();
    }
}

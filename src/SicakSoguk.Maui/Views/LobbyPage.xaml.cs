using SicakSoguk.Maui.ViewModels;

namespace SicakSoguk.Maui.Views;

public partial class LobbyPage : ContentPage
{
    private readonly LobbyViewModel _viewModel;

    public LobbyPage(LobbyViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.InitializeAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _viewModel.Cleanup();
    }
}

using SicakSoguk.Maui.ViewModels;

namespace SicakSoguk.Maui.Views;

public partial class GameRoundPage : ContentPage
{
    private readonly GameRoundViewModel _viewModel;

    public GameRoundPage(GameRoundViewModel viewModel)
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

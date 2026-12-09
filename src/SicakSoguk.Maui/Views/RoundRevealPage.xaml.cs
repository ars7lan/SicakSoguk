using SicakSoguk.Maui.ViewModels;

namespace SicakSoguk.Maui.Views;

public partial class RoundRevealPage : ContentPage
{
    private readonly RoundRevealViewModel _viewModel;

    public RoundRevealPage(RoundRevealViewModel viewModel)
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

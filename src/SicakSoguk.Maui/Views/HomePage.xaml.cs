using SicakSoguk.Maui.ViewModels;

namespace SicakSoguk.Maui.Views;

public partial class HomePage : ContentPage
{
    private readonly HomeViewModel _viewModel;

    public HomePage(HomeViewModel viewModel)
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

    private void OnCodeEntryTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (sender is not Entry current)
            return;

        if (!string.IsNullOrEmpty(e.NewTextValue) && e.NewTextValue.Length == 1)
        {
            if (current == CodeEntry1) CodeEntry2.Focus();
            else if (current == CodeEntry2) CodeEntry3.Focus();
            else if (current == CodeEntry3) CodeEntry4.Focus();
        }
        else if (string.IsNullOrEmpty(e.NewTextValue) && !string.IsNullOrEmpty(e.OldTextValue))
        {
            if (current == CodeEntry4) CodeEntry3.Focus();
            else if (current == CodeEntry3) CodeEntry2.Focus();
            else if (current == CodeEntry2) CodeEntry1.Focus();
        }
    }
}

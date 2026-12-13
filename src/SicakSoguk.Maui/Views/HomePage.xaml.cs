using System.Linq;
using SicakSoguk.Maui.Services;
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

    private async void OnRecentMatchesClicked(object? sender, EventArgs e)
    {
        var apiService = IPlatformApplication.Current?.Services.GetService<ApiService>();
        if (apiService is null)
            return;

        await Navigation.PushModalAsync(new RecentMatchesPage(apiService));
    }

    private void OnCodeEntryTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (sender is not Entry currentEntry || currentEntry.Parent is not Border currentBorder || currentBorder.Parent is not Grid grid)
            return;

        var entries = grid.Children
            .OfType<Border>()
            .Select(b => b.Content)
            .OfType<Entry>()
            .ToList();

        var index = entries.IndexOf(currentEntry);
        if (index < 0)
            return;

        if (!string.IsNullOrEmpty(e.NewTextValue) && index < entries.Count - 1)
            entries[index + 1].Focus();
        else if (string.IsNullOrEmpty(e.NewTextValue) && index > 0)
            entries[index - 1].Focus();
    }
}

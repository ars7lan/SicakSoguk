using SicakSoguk.Maui.Services;

namespace SicakSoguk.Maui.Views;

public partial class RecentMatchesPage : ContentPage
{
    private sealed record RecentMatchRow(string RoomCode, string WinnerLabel, string PlayedAtText);

    private readonly ApiService _apiService;

    public RecentMatchesPage(ApiService apiService)
    {
        InitializeComponent();
        _apiService = apiService;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadMatchesAsync(showSpinner: true);
    }

    private async void OnRefreshing(object? sender, EventArgs e)
    {
        await LoadMatchesAsync(showSpinner: false);
        MatchesRefreshView.IsRefreshing = false;
    }

    private async void OnCloseTapped(object? sender, TappedEventArgs e)
    {
        await Navigation.PopModalAsync();
    }

    private async Task LoadMatchesAsync(bool showSpinner)
    {
        try
        {
            if (showSpinner)
            {
                LoadingIndicator.IsVisible = true;
                LoadingIndicator.IsRunning = true;
            }

            var items = await _apiService.GetRecentMatchesAsync();
            MatchesCollectionView.ItemsSource = items
                .Select(m => new RecentMatchRow(
                    $"#{m.RoomCode}",
                    m.WinnerLabel,
                    m.PlayedAtUtc?.ToLocalTime().ToString("dd MMM HH:mm") ?? "Yeni"))
                .ToList();
        }
        catch
        {
            MatchesCollectionView.ItemsSource = Array.Empty<RecentMatchRow>();
        }
        finally
        {
            LoadingIndicator.IsRunning = false;
            LoadingIndicator.IsVisible = false;
        }
    }
}

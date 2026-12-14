using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SicakSoguk.Maui.Services;
using SicakSoguk.Maui.Views;
using SicakSoguk.Shared;
using SicakSoguk.Shared.Contracts;

namespace SicakSoguk.Maui.ViewModels;

public partial class HomeViewModel : ObservableObject
{
    private readonly ApiService _apiService;
    private readonly SessionState _session;
    private readonly IRewardedAdService _rewardedAdService;

    [ObservableProperty]
    private string _displayName = "Fatih";

    [ObservableProperty]
    private int _ticketCount = 3;

    [ObservableProperty]
    private Difficulty _selectedDifficulty = Difficulty.Hard;

    [ObservableProperty]
    private int _selectedRoundDurationSeconds = 15;

    [ObservableProperty]
    private bool _isBluffMode = true;

    [ObservableProperty]
    private string _codeChar1 = string.Empty;

    [ObservableProperty]
    private string _codeChar2 = string.Empty;

    [ObservableProperty]
    private string _codeChar3 = string.Empty;

    [ObservableProperty]
    private string _codeChar4 = string.Empty;

    [ObservableProperty]
    private string? _joinErrorMessage;

    [ObservableProperty]
    private bool _isBusy;

    public HomeViewModel(
        ApiService apiService,
        SessionState session,
        IRewardedAdService? rewardedAdService = null)
    {
        _apiService = apiService;
        _session = session;
        _rewardedAdService = rewardedAdService
            ?? IPlatformApplication.Current?.Services.GetService<IRewardedAdService>()
            ?? new RewardedAdService();
    }

    public RoomSettingsDto CurrentRoomSettings => new(
        SelectedDifficulty,
        SelectedRoundDurationSeconds,
        OpenTemperatureMode: !IsBluffMode);

    public string EnteredRoomCode =>
        $"{CodeChar1}{CodeChar2}{CodeChar3}{CodeChar4}".Trim().ToUpperInvariant();

    public async Task InitializeAsync()
    {
        if (IsBusy)
            return;

        try
        {
            IsBusy = true;
            JoinErrorMessage = null;

            var ok = await _apiService.EnsureAuthenticatedAsync();
            if (!ok)
            {
                JoinErrorMessage = _apiService.LastAuthError ?? $"Sunucuya bağlanılamadı ({_apiService.BaseUrl}).";
                return;
            }

            DisplayName = _session.DisplayName;
            var wallet = await _apiService.RefreshWalletAsync() ?? _session.Wallet;
            if (wallet is not null)
                TicketCount = wallet.TicketsRemaining;
        }
        catch (Exception ex)
        {
            JoinErrorMessage = $"Bağlantı hatası: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void SelectDifficulty(Difficulty difficulty)
    {
        SelectedDifficulty = difficulty;
    }

    [RelayCommand]
    private void SelectRoundDuration(int seconds)
    {
        SelectedRoundDurationSeconds = seconds;
    }

    [RelayCommand]
    private void ToggleBluffMode()
    {
        IsBluffMode = !IsBluffMode;
    }

    [RelayCommand]
    private async Task CreateRoomAsync()
    {
        if (IsBusy)
            return;

        if (TicketCount <= 0)
        {
            await OpenTicketsInfoAsync();
            if (TicketCount <= 0)
                return;
        }

        try
        {
            IsBusy = true;
            JoinErrorMessage = null;

            var snapshot = await _apiService.CreateRoomAsync(CurrentRoomSettings);
            if (snapshot is null)
            {
                JoinErrorMessage = "Sunucudan oda bilgisi alınamadı.";
                return;
            }

            if (!string.IsNullOrWhiteSpace(_session.DisplayName))
                DisplayName = _session.DisplayName;

            var currentUserId = _session.UserIdString;
            if (string.IsNullOrEmpty(currentUserId))
                currentUserId = snapshot.Players.FirstOrDefault()?.UserId ?? string.Empty;

            await Shell.Current.GoToAsync("LobbyPage", new Dictionary<string, object>
            {
                ["RoomSnapshot"] = snapshot,
                ["CurrentUserId"] = currentUserId,
                ["TicketCount"] = TicketCount
            });
        }
        catch (Exception ex)
        {
            JoinErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task JoinRoomAsync()
    {
        if (IsBusy)
            return;

        var code = EnteredRoomCode;
        if (code.Length != 4)
        {
            JoinErrorMessage = "Lütfen 4 haneli oda kodunu eksiksiz gir.";
            return;
        }

        try
        {
            IsBusy = true;
            JoinErrorMessage = null;

            var snapshot = await _apiService.JoinRoomAsync(code);
            if (snapshot is null)
            {
                JoinErrorMessage = "Odaya katılınamadı.";
                return;
            }

            if (!string.IsNullOrWhiteSpace(_session.DisplayName))
                DisplayName = _session.DisplayName;

            var currentUserId = _session.UserIdString;
            if (string.IsNullOrEmpty(currentUserId))
                currentUserId = snapshot.Players.LastOrDefault()?.UserId ?? string.Empty;

            await Shell.Current.GoToAsync("LobbyPage", new Dictionary<string, object>
            {
                ["RoomSnapshot"] = snapshot,
                ["CurrentUserId"] = currentUserId,
                ["TicketCount"] = TicketCount
            });
        }
        catch (Exception ex)
        {
            JoinErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task OpenHistoryAsync()
    {
        if (IsBusy)
            return;

        await Shell.Current.Navigation.PushModalAsync(new RecentMatchesPage(_apiService));
    }

    [RelayCommand]
    private async Task OpenTicketsInfoAsync()
    {
        if (IsBusy)
            return;

        var watchAd = await Shell.Current.DisplayAlertAsync(
            "Günlük Bilet Cüzdanı",
            $"Kalan biletin: {TicketCount}.\nHer gün UTC 00:00'da ücretsiz biletlerin yenilenir.\n\nHemen +2 Bilet kazanmak için ödüllü reklam izlemek ister misin?",
            "Reklam İzle (+2 Bilet)",
            "Kapat");

        if (!watchAd)
            return;

        try
        {
            IsBusy = true;
            var result = await _rewardedAdService.ShowRewardedTicketAdAsync();
            if (result.Completed)
            {
                var wallet = await _apiService.ClaimAdRewardAsync(result.TicketsGranted);
                TicketCount = wallet?.TicketsRemaining ?? (TicketCount + result.TicketsGranted);
                await Shell.Current.DisplayAlertAsync("Bilet Kazanıldı!", result.Message, "Harika");
            }
            else
            {
                await Shell.Current.DisplayAlertAsync("Bilgi", result.Message, "Tamam");
            }
        }
        catch (Exception ex)
        {
            await Shell.Current.DisplayAlertAsync("Hata", $"Reklam akışı tamamlanamadı: {ex.Message}", "Tamam");
        }
        finally
        {
            IsBusy = false;
        }
    }
}

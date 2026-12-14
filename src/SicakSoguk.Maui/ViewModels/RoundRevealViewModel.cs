using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SicakSoguk.Maui.Services;
using SicakSoguk.Shared;
using SicakSoguk.Shared.Contracts;

namespace SicakSoguk.Maui.ViewModels;

public partial class RoundRevealViewModel : ObservableObject, IQueryAttributable
{
    private const double RevealDurationSeconds = 5.0;

    private readonly GameHubClient _hubClient;
    private readonly SessionState _session;
    private readonly ApiService _apiService;
    private readonly IRewardedAdService _rewardedAdService;

    private readonly List<MapNodeDto> _mapNodes = new();
    private IDispatcherTimer? _progressTimer;
    private double _elapsedSeconds;
    private string? _secretLeafId;
    private bool _isSubscribed;
    private bool _isNavigating;

    [ObservableProperty]
    private RoomSnapshotDto _roomSnapshot = new(
        string.Empty,
        default,
        new RoomSettingsDto(Difficulty.Hard, 15),
        1,
        3,
        Array.Empty<PlayerLobbyDto>());

    [ObservableProperty]
    private RoundRevealDto _roundReveal = new(
        1,
        Array.Empty<PlayerRevealDto>(),
        false);

    [ObservableProperty]
    private string _currentUserId = string.Empty;

    [ObservableProperty]
    private bool _isOpenTemperatureMode;

    [ObservableProperty]
    private double _revealProgress = 1.0;

    [ObservableProperty]
    private int _remainingSeconds = 5;

    [ObservableProperty]
    private string _nextActionText = "Sonraki Tur";

    [ObservableProperty]
    private string _secretLeafName = string.Empty;

    [ObservableProperty]
    private bool _hasSecretLeaf;

    [ObservableProperty]
    private string _endBannerTitle = "Tam İsabet! Hedef Bulundu!";

    [ObservableProperty]
    private bool _showEndBanner;

    [ObservableProperty]
    private bool _isGameFinished;

    [ObservableProperty]
    private bool _isBusy;

    public RoundRevealViewModel(
        GameHubClient hubClient,
        SessionState session,
        ApiService? apiService = null,
        IRewardedAdService? rewardedAdService = null)
    {
        _hubClient = hubClient;
        _session = session;
        _apiService = apiService
            ?? IPlatformApplication.Current?.Services.GetService<ApiService>()
            ?? new ApiService(session);
        _rewardedAdService = rewardedAdService
            ?? IPlatformApplication.Current?.Services.GetService<IRewardedAdService>()
            ?? new RewardedAdService();

        CurrentUserId = session.UserIdString;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("RoomSnapshot", out var snapshotObj) && snapshotObj is RoomSnapshotDto snapshot)
        {
            RoomSnapshot = snapshot;
            IsOpenTemperatureMode = snapshot.Settings.OpenTemperatureMode;
        }

        if (query.TryGetValue("CurrentUserId", out var userIdObj) && userIdObj is string userId && !string.IsNullOrWhiteSpace(userId))
            CurrentUserId = userId;
        else if (!string.IsNullOrWhiteSpace(_session.UserIdString))
            CurrentUserId = _session.UserIdString;

        if (query.TryGetValue("RoundReveal", out var revealObj) && revealObj is RoundRevealDto reveal)
            RoundReveal = reveal;
        else if (query.TryGetValue("Reveal", out var altRevealObj) && altRevealObj is RoundRevealDto altReveal)
            RoundReveal = altReveal;

        if (query.TryGetValue("MapNodes", out var nodesObj) && nodesObj is IEnumerable<MapNodeDto> mapNodes)
        {
            _mapNodes.Clear();
            _mapNodes.AddRange(mapNodes);
        }

        if (query.TryGetValue("IsOpenTemperatureMode", out var openModeObj) && openModeObj is bool openMode)
            IsOpenTemperatureMode = openMode;

        if (query.TryGetValue("SecretLeafId", out var secretObj) && secretObj is string secretId)
            _secretLeafId = secretId;

        var finishedFlag = query.TryGetValue("IsGameFinished", out var finishedObj) && finishedObj is bool f && f;
        IsGameFinished = finishedFlag || RoundReveal.TargetFound || RoundReveal.RoundNumber >= RoomSnapshot.TotalRounds;

        UpdateSecretLeafDisplayName();
        UpdateBannerAndActionState();
    }

    public async Task InitializeAsync()
    {
        _isNavigating = false;
        SubscribeToHub();
        StartRevealTimer();

        if (!IsGameFinished && !string.IsNullOrWhiteSpace(RoomSnapshot.RoomCode))
        {
            try
            {
                await _hubClient.EnsureConnectedAsync();
            }
            catch
            {
                // Bağlantı kesildiyse otomatik yeniden bağlanma devrede
            }
        }
    }

    public void Cleanup()
    {
        StopRevealTimer();

        if (!_isSubscribed)
            return;

        _hubClient.RoomUpdated -= OnRoomUpdated;
        _hubClient.RoundStarted -= OnRoundStarted;
        _hubClient.GameFinished -= OnGameFinished;
        _hubClient.GameStateSynced -= OnGameStateSynced;
        _isSubscribed = false;
    }

    public void StartRevealTimer()
    {
        StopRevealTimer();

        _elapsedSeconds = 0;
        RevealProgress = 1.0;
        RemainingSeconds = (int)RevealDurationSeconds;

        _progressTimer = Application.Current?.Dispatcher.CreateTimer();
        if (_progressTimer is null)
            return;

        _progressTimer.Interval = TimeSpan.FromMilliseconds(100);
        _progressTimer.Tick += OnProgressTick;
        _progressTimer.Start();
    }

    public void StopRevealTimer()
    {
        if (_progressTimer is null)
            return;

        _progressTimer.Stop();
        _progressTimer.Tick -= OnProgressTick;
        _progressTimer = null;
    }

    private void SubscribeToHub()
    {
        if (_isSubscribed)
            return;

        _hubClient.RoomUpdated += OnRoomUpdated;
        _hubClient.RoundStarted += OnRoundStarted;
        _hubClient.GameFinished += OnGameFinished;
        _hubClient.GameStateSynced += OnGameStateSynced;
        _isSubscribed = true;
    }

    private async void OnProgressTick(object? sender, EventArgs e)
    {
        _elapsedSeconds += 0.1;
        var ratio = Math.Max(0.0, 1.0 - (_elapsedSeconds / RevealDurationSeconds));
        RevealProgress = ratio;
        RemainingSeconds = Math.Max(0, (int)Math.Ceiling(RevealDurationSeconds - _elapsedSeconds));

        if (_elapsedSeconds < RevealDurationSeconds)
            return;

        StopRevealTimer();

        if (IsGameFinished)
        {
            NextActionText = "Ana Ekrana Dön";
            return;
        }

        NextActionText = "Yeni tur başlıyor...";
        if (!string.IsNullOrWhiteSpace(RoomSnapshot.RoomCode))
        {
            try
            {
                await _hubClient.RequestSyncAsync(RoomSnapshot.RoomCode);
            }
            catch
            {
                // Sunucu RoundStarted yayınını bekliyor
            }
        }
    }

    private void OnRoomUpdated(RoomSnapshotDto snapshot)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            RoomSnapshot = snapshot;
        });
    }

    private void OnGameFinished(RoundRevealDto finalReveal, string secretLeafId)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            RoundReveal = finalReveal;
            _secretLeafId = secretLeafId;
            IsGameFinished = true;
            UpdateSecretLeafDisplayName();
            UpdateBannerAndActionState();
        });
    }

    private void OnRoundStarted(int roundNumber, int durationSeconds, IReadOnlyList<MapNodeDto> mapNodes)
    {
        NavigateToNextRound(roundNumber, durationSeconds, mapNodes);
    }

    private void OnGameStateSynced(RoomSnapshotDto snapshot, int remainingSeconds, IReadOnlyList<MapNodeDto> mapNodes)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            RoomSnapshot = snapshot;
            if (!IsGameFinished && snapshot.CurrentRound > RoundReveal.RoundNumber && mapNodes.Count > 0)
            {
                var duration = remainingSeconds > 0 ? remainingSeconds : snapshot.Settings.RoundDurationSeconds;
                NavigateToNextRound(snapshot.CurrentRound, duration, mapNodes);
            }
        });
    }

    private void NavigateToNextRound(int roundNumber, int durationSeconds, IReadOnlyList<MapNodeDto> mapNodes)
    {
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (_isNavigating)
                return;

            _isNavigating = true;
            Cleanup();

            await Shell.Current.GoToAsync("GameRoundPage", new Dictionary<string, object>
            {
                ["RoomSnapshot"] = RoomSnapshot with { CurrentRound = roundNumber },
                ["CurrentUserId"] = CurrentUserId,
                ["RoundNumber"] = roundNumber,
                ["DurationSeconds"] = durationSeconds,
                ["MapNodes"] = mapNodes.ToList()
            });
        });
    }

    private void UpdateSecretLeafDisplayName()
    {
        if (string.IsNullOrWhiteSpace(_secretLeafId))
        {
            SecretLeafName = string.Empty;
            HasSecretLeaf = false;
            return;
        }

        var match = _mapNodes.FirstOrDefault(n => n.Id == _secretLeafId);
        SecretLeafName = match?.DisplayName ?? _secretLeafId;
        HasSecretLeaf = !string.IsNullOrWhiteSpace(SecretLeafName);
    }

    private void UpdateBannerAndActionState()
    {
        ShowEndBanner = IsGameFinished || RoundReveal.TargetFound;
        EndBannerTitle = RoundReveal.TargetFound
            ? "Tam İsabet! Hedef Bulundu!"
            : "Oyun Bitti! Turlar Tamamlandı";
        NextActionText = IsGameFinished ? "Ana Ekrana Dön" : "Sonraki Tur";
    }

    [RelayCommand]
    private async Task ProceedToNextAsync()
    {
        if (_isNavigating || IsBusy)
            return;

        if (IsGameFinished)
        {
            _isNavigating = true;
            Cleanup();
            await _hubClient.DisconnectAsync();
            await Shell.Current.GoToAsync("//HomePage");
            return;
        }

        NextActionText = "Yeni tur bekleniyor...";
        if (!string.IsNullOrWhiteSpace(RoomSnapshot.RoomCode))
        {
            try
            {
                await _hubClient.RequestSyncAsync(RoomSnapshot.RoomCode);
            }
            catch
            {
                // Sunucu tur geçişi bekleniyor
            }
        }
    }

    [RelayCommand]
    private async Task PlayAgainAsync()
    {
        if (_isNavigating || IsBusy)
            return;

        try
        {
            IsBusy = true;

            var wallet = await _apiService.RefreshWalletAsync() ?? _session.Wallet;
            var tickets = wallet?.TicketsRemaining ?? 0;

            if (tickets <= 0)
            {
                var watchAd = await Shell.Current.DisplayAlertAsync(
                    "Bilet Yetersiz",
                    "Yeni oda kurmak için biletin kalmadı. Ödüllü reklam izleyerek hemen +2 Bilet kazanmak ister misin?",
                    "Reklam İzle (+2 Bilet)",
                    "Vazgeç");

                if (!watchAd)
                    return;

                var adResult = await _rewardedAdService.ShowRewardedTicketAdAsync();
                if (!adResult.Completed)
                {
                    await Shell.Current.DisplayAlertAsync("Bilgi", adResult.Message, "Tamam");
                    return;
                }

                var updatedWallet = await _apiService.ClaimAdRewardAsync(adResult.TicketsGranted);
                tickets = updatedWallet?.TicketsRemaining ?? adResult.TicketsGranted;
            }

            var newSnapshot = await _apiService.CreateRoomAsync(RoomSnapshot.Settings);
            if (newSnapshot is null)
            {
                await Shell.Current.DisplayAlertAsync("Hata", "Yeni oda oluşturulamadı.", "Tamam");
                return;
            }

            var userId = !string.IsNullOrWhiteSpace(_session.UserIdString)
                ? _session.UserIdString
                : (newSnapshot.Players.FirstOrDefault()?.UserId ?? CurrentUserId);

            _isNavigating = true;
            Cleanup();
            await _hubClient.DisconnectAsync();

            var navParams = new Dictionary<string, object>
            {
                ["RoomSnapshot"] = newSnapshot,
                ["CurrentUserId"] = userId,
                ["TicketCount"] = tickets
            };

            try
            {
                await Shell.Current.GoToAsync("//HomePage/LobbyPage", navParams);
            }
            catch
            {
                await Shell.Current.GoToAsync("LobbyPage", navParams);
            }
        }
        catch (Exception ex)
        {
            await Shell.Current.DisplayAlertAsync("Tekrar Oyna", ex.Message, "Tamam");
        }
        finally
        {
            IsBusy = false;
        }
    }
}

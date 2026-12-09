using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SicakSoguk.Shared;
using SicakSoguk.Shared.Contracts;

namespace SicakSoguk.Maui.ViewModels;

public partial class RoundRevealViewModel : ObservableObject, IQueryAttributable
{
    private const double RevealDurationSeconds = 5.0;
    private IDispatcherTimer? _progressTimer;
    private double _elapsedSeconds;

    [ObservableProperty]
    private RoomSnapshotDto _roomSnapshot = new(
        RoomCode: "K7M9",
        State: RoomState.RoundReveal,
        Settings: new RoomSettingsDto(Difficulty.Hard, 15, OpenTemperatureMode: false),
        CurrentRound: 3,
        TotalRounds: 7,
        Players: new List<PlayerLobbyDto>());

    [ObservableProperty]
    private RoundRevealDto _roundReveal = new(
        RoundNumber: 3,
        PlayerResults: new List<PlayerRevealDto>
        {
            new("user-host", "Fatih", "Marmara", "Galata Kulesi", Temperature.VeryHot, 80, 170),
            new("bot-ece", "Ece", "Ege", null, null, 40, 130),
            new("bot-mert", "Mert", "Akdeniz", null, null, 20, 95),
            new("bot-selin", "Selin", "Marmara", null, null, 60, 145)
        },
        TargetFound: false);

    [ObservableProperty]
    private string _currentUserId = "user-host";

    [ObservableProperty]
    private bool _isOpenTemperatureMode;

    [ObservableProperty]
    private double _revealProgress = 1.0;

    [ObservableProperty]
    private int _remainingSeconds = 5;

    [ObservableProperty]
    private string _nextActionText = "Sonraki Tur";

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("RoomSnapshot", out var snapshotObj) && snapshotObj is RoomSnapshotDto snapshot)
        {
            RoomSnapshot = snapshot;
            IsOpenTemperatureMode = snapshot.Settings.OpenTemperatureMode;
        }

        if (query.TryGetValue("RoundReveal", out var revealObj) && revealObj is RoundRevealDto reveal)
        {
            RoundReveal = reveal;
        }

        if (query.TryGetValue("CurrentUserId", out var uidObj) && uidObj is string uid)
        {
            CurrentUserId = uid;
        }

        bool isFinalRound = RoundReveal.TargetFound || RoomSnapshot.CurrentRound >= RoomSnapshot.TotalRounds;
        NextActionText = isFinalRound ? "Oyunu Bitir" : "Sonraki Tur";

        StartRevealTimer();
    }

    public void StartRevealTimer()
    {
        StopRevealTimer();
        _elapsedSeconds = 0;
        RevealProgress = 1.0;
        RemainingSeconds = 5;

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null)
            return;

        _progressTimer = dispatcher.CreateTimer();
        _progressTimer.Interval = TimeSpan.FromMilliseconds(50);
        _progressTimer.Tick += OnProgressTick;
        _progressTimer.Start();
    }

    public void StopRevealTimer()
    {
        if (_progressTimer is not null)
        {
            _progressTimer.Tick -= OnProgressTick;
            _progressTimer.Stop();
            _progressTimer = null;
        }
    }

    private async void OnProgressTick(object? sender, EventArgs e)
    {
        _elapsedSeconds += 0.05;
        double remaining = Math.Max(0, RevealDurationSeconds - _elapsedSeconds);
        RevealProgress = remaining / RevealDurationSeconds;
        RemainingSeconds = (int)Math.Ceiling(remaining);

        if (_elapsedSeconds >= RevealDurationSeconds)
        {
            StopRevealTimer();
            await ProceedToNextAsync();
        }
    }

    [RelayCommand]
    private async Task ProceedToNextAsync()
    {
        StopRevealTimer();

        if (Shell.Current is null)
            return;

        bool isGameFinished = RoundReveal.TargetFound || RoomSnapshot.CurrentRound >= RoomSnapshot.TotalRounds;
        if (isGameFinished)
        {
            await Shell.Current.GoToAsync("//HomePage");
            return;
        }

        var nextRoundSnapshot = RoomSnapshot with
        {
            State = RoomState.RoundActive,
            CurrentRound = RoomSnapshot.CurrentRound + 1
        };

        await Shell.Current.GoToAsync("GameRoundPage", new Dictionary<string, object>
        {
            ["RoomSnapshot"] = nextRoundSnapshot,
            ["CurrentUserId"] = CurrentUserId
        });
    }
}

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SicakSoguk.Maui.Services;
using SicakSoguk.Shared;
using SicakSoguk.Shared.Contracts;

namespace SicakSoguk.Maui.ViewModels;

public partial class LobbyViewModel : ObservableObject, IQueryAttributable
{
    private readonly GameHubClient _hubClient;
    private readonly SessionState _session;
    private readonly IRoomInviteService _roomInviteService;

    private bool _isSubscribed;
    private bool _isNavigatingToGame;

    [ObservableProperty]
    private RoomSnapshotDto _roomSnapshot = new(
        "K7M9",
        default,
        new RoomSettingsDto(Difficulty.Hard, 15),
        0,
        3,
        Array.Empty<PlayerLobbyDto>());

    [ObservableProperty]
    private string _currentUserId = string.Empty;

    [ObservableProperty]
    private int _ticketCount = 3;

    [ObservableProperty]
    private string _chatInputText = string.Empty;

    [ObservableProperty]
    private bool _isCodeCopied;

    [ObservableProperty]
    private bool _isHost;

    [ObservableProperty]
    private bool _canAddBot;

    [ObservableProperty]
    private bool _canStartGame;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string? _statusMessage;

    public ObservableCollection<ChatMessageDto> ChatMessages { get; } = new();

    public LobbyViewModel(
        GameHubClient hubClient,
        SessionState session,
        IRoomInviteService? roomInviteService = null)
    {
        _hubClient = hubClient;
        _session = session;
        _roomInviteService = roomInviteService
            ?? IPlatformApplication.Current?.Services.GetService<IRoomInviteService>()
            ?? new RoomInviteService();

        CurrentUserId = session.UserIdString;
        if (session.Wallet is not null)
            TicketCount = session.Wallet.TicketsRemaining;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("RoomSnapshot", out var snapshotObj) && snapshotObj is RoomSnapshotDto snapshot)
            RoomSnapshot = snapshot;

        if (query.TryGetValue("CurrentUserId", out var userIdObj) && userIdObj is string userId && !string.IsNullOrWhiteSpace(userId))
            CurrentUserId = userId;
        else if (!string.IsNullOrWhiteSpace(_session.UserIdString))
            CurrentUserId = _session.UserIdString;

        if (query.TryGetValue("TicketCount", out var ticketsObj) && ticketsObj is int tickets)
            TicketCount = tickets;

        RefreshDerivedFlags();
    }

    public async Task InitializeAsync()
    {
        _isNavigatingToGame = false;
        SubscribeToHub();

        if (string.IsNullOrWhiteSpace(RoomSnapshot.RoomCode))
            return;

        try
        {
            IsBusy = true;
            StatusMessage = null;
            await _hubClient.EnsureConnectedAsync();
            await _hubClient.RequestSyncAsync(RoomSnapshot.RoomCode);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Lobi bağlantısı kurulamadı: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void Cleanup()
    {
        if (!_isSubscribed)
            return;

        _hubClient.RoomUpdated -= OnRoomUpdated;
        _hubClient.ChatMessageReceived -= OnChatMessageReceived;
        _hubClient.RoundStarted -= OnRoundStarted;
        _hubClient.GameStateSynced -= OnGameStateSynced;
        _hubClient.ErrorOccurred -= OnErrorOccurred;
        _isSubscribed = false;
    }

    private void SubscribeToHub()
    {
        if (_isSubscribed)
            return;

        _hubClient.RoomUpdated += OnRoomUpdated;
        _hubClient.ChatMessageReceived += OnChatMessageReceived;
        _hubClient.RoundStarted += OnRoundStarted;
        _hubClient.GameStateSynced += OnGameStateSynced;
        _hubClient.ErrorOccurred += OnErrorOccurred;
        _isSubscribed = true;
    }

    private void OnRoomUpdated(RoomSnapshotDto snapshot)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            RoomSnapshot = snapshot;
            RefreshDerivedFlags();
        });
    }

    private void OnGameStateSynced(RoomSnapshotDto snapshot, int remainingSeconds, IReadOnlyList<MapNodeDto> mapNodes)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            RoomSnapshot = snapshot;
            RefreshDerivedFlags();
        });
    }

    private void OnChatMessageReceived(ChatMessageDto message)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (ChatMessages.All(m => m.MessageId != message.MessageId))
                ChatMessages.Add(message);
        });
    }

    private void OnRoundStarted(int roundNumber, int durationSeconds, IReadOnlyList<MapNodeDto> mapNodes)
    {
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (_isNavigatingToGame)
                return;

            _isNavigatingToGame = true;
            Cleanup();

            await Shell.Current.GoToAsync("GameRoundPage", new Dictionary<string, object>
            {
                ["RoomSnapshot"] = RoomSnapshot,
                ["CurrentUserId"] = CurrentUserId,
                ["RoundNumber"] = roundNumber,
                ["DurationSeconds"] = durationSeconds,
                ["MapNodes"] = mapNodes
            });
        });
    }

    private void OnErrorOccurred(string errorCode, string message)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            StatusMessage = message;
        });
    }

    private void RefreshDerivedFlags()
    {
        IsHost = RoomSnapshot.Players.Any(p => p.UserId == CurrentUserId && p.IsHost);
        CanAddBot = IsHost && RoomSnapshot.Players.Count < GameConstants.MaxPlayers;
        CanStartGame = IsHost && RoomSnapshot.Players.Count >= 2;
    }

    [RelayCommand]
    private async Task CopyRoomCodeAsync()
    {
        if (string.IsNullOrWhiteSpace(RoomSnapshot.RoomCode))
            return;

        await _roomInviteService.CopyRoomCodeAsync(RoomSnapshot.RoomCode);
        IsCodeCopied = true;
        await Task.Delay(1800);
        IsCodeCopied = false;
    }

    [RelayCommand]
    private async Task ShareRoomInviteAsync()
    {
        if (string.IsNullOrWhiteSpace(RoomSnapshot.RoomCode))
            return;

        var difficultyLabel = RoomSnapshot.Settings.Difficulty.ToString() switch
        {
            "Easy" => "Kolay",
            "Medium" => "Orta",
            "Hard" => "Zor",
            "ExtraHard" => "Samsun",
            _ => null
        };

        await _roomInviteService.ShareRoomInviteAsync(RoomSnapshot.RoomCode, difficultyLabel);
    }

    [RelayCommand]
    private async Task AddBotAsync()
    {
        if (IsBusy || !CanAddBot)
            return;

        try
        {
            IsBusy = true;
            StatusMessage = null;
            var updated = await _hubClient.AddBotAsync(RoomSnapshot.RoomCode);
            RoomSnapshot = updated;
            RefreshDerivedFlags();
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RemovePlayerAsync(PlayerLobbyDto? player)
    {
        if (player is null || IsBusy || !IsHost || player.IsHost || player.UserId == CurrentUserId)
            return;

        try
        {
            IsBusy = true;
            StatusMessage = null;
            var updated = await _hubClient.RemovePlayerAsync(RoomSnapshot.RoomCode, player.UserId);
            RoomSnapshot = updated;
            RefreshDerivedFlags();
            GameFeedbackService.TapNode();
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SendChatMessageAsync()
    {
        var content = ChatInputText?.Trim();
        if (string.IsNullOrWhiteSpace(content))
            return;

        try
        {
            ChatInputText = string.Empty;
            await _hubClient.SendChatAsync(RoomSnapshot.RoomCode, content);
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
        }
    }

    [RelayCommand]
    private async Task StartGameAsync()
    {
        if (IsBusy || !CanStartGame)
            return;

        try
        {
            IsBusy = true;
            StatusMessage = null;
            await _hubClient.StartGameAsync(RoomSnapshot.RoomCode);
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task LeaveLobbyAsync()
    {
        Cleanup();
        await _hubClient.DisconnectAsync();
        await Shell.Current.GoToAsync("..");
    }
}

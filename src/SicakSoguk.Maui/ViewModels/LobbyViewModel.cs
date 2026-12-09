using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SicakSoguk.Shared;
using SicakSoguk.Shared.Contracts;

namespace SicakSoguk.Maui.ViewModels;

public partial class LobbyViewModel : ObservableObject, IQueryAttributable
{
    private static readonly (string Name, string Id)[] BotPool =
    [
        ("Ece", "bot-ece"),
        ("Mert", "bot-mert"),
        ("Selin", "bot-selin")
    ];

    [ObservableProperty]
    private RoomSnapshotDto _roomSnapshot = new(
        RoomCode: "K7M9",
        State: RoomState.WaitingInLobby,
        Settings: new RoomSettingsDto(Difficulty.Hard, 15, OpenTemperatureMode: false),
        CurrentRound: 0,
        TotalRounds: 7,
        Players: new List<PlayerLobbyDto>
        {
            new("user-host", "Fatih", IsHost: true, IsBot: false, IsReady: true)
        });

    [ObservableProperty]
    private string _currentUserId = "user-host";

    [ObservableProperty]
    private int _ticketCount = 3;

    [ObservableProperty]
    private string _chatInputText = string.Empty;

    [ObservableProperty]
    private bool _isCodeCopied;

    [ObservableProperty]
    private bool _canAddBot = true;

    [ObservableProperty]
    private bool _canStartGame = true;

    public ObservableCollection<ChatMessageDto> ChatMessages { get; } = new()
    {
        new ChatMessageDto(
            MessageId: "msg-1",
            SenderId: "system",
            SenderName: "Oda",
            Content: "Oda hazır! Arkadaşlarını davet et veya bot ekle.",
            SentAtUtc: DateTimeOffset.UtcNow)
    };

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("RoomSnapshot", out var snapshotObj) && snapshotObj is RoomSnapshotDto snapshot)
        {
            RoomSnapshot = snapshot;
            RefreshDerivedFlags();
        }

        if (query.TryGetValue("CurrentUserId", out var uidObj) && uidObj is string uid)
        {
            CurrentUserId = uid;
        }

        if (query.TryGetValue("TicketCount", out var ticketObj) && ticketObj is int tickets)
        {
            TicketCount = tickets;
        }
    }

    private void RefreshDerivedFlags()
    {
        CanAddBot = RoomSnapshot.Players.Count < 4;
        CanStartGame = RoomSnapshot.Players.Count >= 2 && TicketCount > 0;
    }

    [RelayCommand]
    private async Task CopyRoomCodeAsync()
    {
        await Clipboard.Default.SetTextAsync(RoomSnapshot.RoomCode);
        IsCodeCopied = true;
        await Task.Delay(1800);
        IsCodeCopied = false;
    }

    [RelayCommand]
    private void AddBot()
    {
        if (RoomSnapshot.Players.Count >= 4)
            return;

        var existingIds = RoomSnapshot.Players.Select(p => p.UserId).ToHashSet();
        var nextBot = BotPool.FirstOrDefault(b => !existingIds.Contains(b.Id));
        if (string.IsNullOrEmpty(nextBot.Id))
            return;

        var updatedPlayers = RoomSnapshot.Players.ToList();
        updatedPlayers.Add(new PlayerLobbyDto(
            UserId: nextBot.Id,
            DisplayName: nextBot.Name,
            IsHost: false,
            IsBot: true,
            IsReady: true));

        RoomSnapshot = RoomSnapshot with { Players = updatedPlayers };
        RefreshDerivedFlags();
    }

    [RelayCommand]
    private void RemovePlayer(PlayerLobbyDto player)
    {
        if (player.IsHost)
            return;

        var updatedPlayers = RoomSnapshot.Players
            .Where(p => p.UserId != player.UserId)
            .ToList();

        RoomSnapshot = RoomSnapshot with { Players = updatedPlayers };
        RefreshDerivedFlags();
    }

    [RelayCommand]
    private void SendChatMessage()
    {
        var trimmed = ChatInputText?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return;

        var currentPlayer = RoomSnapshot.Players.FirstOrDefault(p => p.UserId == CurrentUserId);
        var senderName = currentPlayer?.DisplayName ?? "Fatih";

        ChatMessages.Add(new ChatMessageDto(
            MessageId: Guid.NewGuid().ToString("N"),
            SenderId: CurrentUserId,
            SenderName: senderName,
            Content: trimmed,
            SentAtUtc: DateTimeOffset.UtcNow));

        ChatInputText = string.Empty;
    }

    [RelayCommand]
    private async Task StartGameAsync()
    {
        if (RoomSnapshot.Players.Count < 2)
        {
            if (Shell.Current is not null)
            {
                await Shell.Current.DisplayAlertAsync(
                    "Oyuncu Gerekli",
                    "Oyunu başlatmak için en az 2 oyuncu veya bot olmalıdır.",
                    "Tamam");
            }
            return;
        }

        if (TicketCount <= 0)
        {
            if (Shell.Current is not null)
            {
                await Shell.Current.DisplayAlertAsync(
                    "Bilet Yetersiz",
                    "Yeni oyun başlatmak için en az 1 bilet gereklidir.",
                    "Tamam");
            }
            return;
        }

        var activeSnapshot = RoomSnapshot with
        {
            State = RoomState.RoundActive,
            CurrentRound = 1
        };

        if (Shell.Current is not null)
        {
            await Shell.Current.GoToAsync("GameRoundPage", new Dictionary<string, object>
            {
                ["RoomSnapshot"] = activeSnapshot,
                ["CurrentUserId"] = CurrentUserId,
                ["ChatMessages"] = ChatMessages.ToList()
            });
        }
    }

    [RelayCommand]
    private async Task LeaveLobbyAsync()
    {
        if (Shell.Current is not null)
        {
            await Shell.Current.GoToAsync("..");
        }
    }
}

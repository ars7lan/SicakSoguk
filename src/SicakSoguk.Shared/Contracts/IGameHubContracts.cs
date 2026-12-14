namespace SicakSoguk.Shared.Contracts;

/// <summary>
/// Sunucunun bağlı mobil cihazlarda tetikleyeceği olaylar (Server -> Client)
/// </summary>
public interface IGameClient
{
    Task RoomUpdated(RoomSnapshotDto snapshot);
    Task RoundStarted(int roundNumber, int durationSeconds, IReadOnlyList<MapNodeDto> mapNodes);
    Task PlayerLockedMove(string userId);
    Task RoundEnded(RoundRevealDto reveal);
    Task GameFinished(RoundRevealDto finalReveal, string secretLeafId);
    Task ReceiveChatMessage(ChatMessageDto message);
    Task JokerApplied(string sourceUserId, string? targetUserId, JokerType jokerType);
    Task SyncGameState(RoomSnapshotDto snapshot, int remainingSeconds, IReadOnlyList<MapNodeDto> mapNodes);
    Task ErrorOccurred(string errorCode, string message);
}

/// <summary>
/// Mobil cihazın sunucuda çağıracağı komutlar (Client -> Server)
/// </summary>
public interface IGameServer
{
    Task<RoomSnapshotDto> CreateRoomAsync(RoomSettingsDto settings);
    Task<RoomSnapshotDto> JoinRoomAsync(string roomCode);
    Task<RoomSnapshotDto> AddBotAsync(string roomCode);
    Task<RoomSnapshotDto> RemovePlayerAsync(string roomCode, string targetUserId);

    Task StartGameAsync(string roomCode);
    Task LockMoveAsync(string roomCode, string leafNodeId);
    Task UseJokerAsync(string roomCode, JokerType jokerType, string? targetUserId);
    Task SendChatAsync(string roomCode, string content);
    Task RequestSyncAsync(string roomCode);
}

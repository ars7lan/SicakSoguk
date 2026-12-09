using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SicakSoguk.Api.Services;
using SicakSoguk.Shared;
using SicakSoguk.Shared.Contracts;

namespace SicakSoguk.Api.Hubs;

[Authorize]
public sealed class GameHub : Hub<IGameClient>, IGameServer
{
    private readonly RoomManagerService _roomManager;

    public GameHub(RoomManagerService roomManager)
    {
        _roomManager = roomManager;
    }

    public async Task<RoomSnapshotDto> CreateRoomAsync(RoomSettingsDto settings)
    {
        try
        {
            var (userId, displayName) = GetCurrentUserOrThrow();
            var snapshot = await _roomManager.CreateRoomAsync(userId, displayName, settings);

            await Groups.AddToGroupAsync(Context.ConnectionId, snapshot.RoomCode);
            return snapshot;
        }
        catch (Exception ex)
        {
            await NotifyAndThrowAsync("CREATE_ROOM_FAILED", ex);
            throw;
        }
    }

    public async Task<RoomSnapshotDto> JoinRoomAsync(string roomCode)
    {
        try
        {
            var (userId, displayName) = GetCurrentUserOrThrow();
            var snapshot = await _roomManager.JoinRoomAsync(roomCode, userId, displayName);

            await Groups.AddToGroupAsync(Context.ConnectionId, snapshot.RoomCode);
            return snapshot;
        }
        catch (Exception ex)
        {
            await NotifyAndThrowAsync("JOIN_ROOM_FAILED", ex);
            throw;
        }
    }

    public async Task StartGameAsync(string roomCode)
    {
        try
        {
            var (userId, _) = GetCurrentUserOrThrow();
            await _roomManager.StartGameAsync(roomCode, userId);
        }
        catch (Exception ex)
        {
            await NotifyAndThrowAsync("START_GAME_FAILED", ex);
            throw;
        }
    }

    public async Task LockMoveAsync(string roomCode, string leafNodeId)
    {
        try
        {
            var (userId, _) = GetCurrentUserOrThrow();
            var room = _roomManager.GetRoomOrThrow(roomCode);
            await room.LockMoveAsync(userId, leafNodeId);
        }
        catch (Exception ex)
        {
            await NotifyAndThrowAsync("LOCK_MOVE_FAILED", ex);
            throw;
        }
    }

    // Gün 10'da doldurulacak sözleşme metotları
    public async Task SendChatAsync(string roomCode, string content)
    {
        try
        {
            var (userId, _) = GetCurrentUserOrThrow();
            var room = _roomManager.GetRoomOrThrow(roomCode);
            await room.SendChatAsync(userId, content);
        }
        catch (Exception ex)
        {
            await NotifyAndThrowAsync("SEND_CHAT_FAILED", ex);
            throw;
        }
    }

    public async Task RequestSyncAsync(string roomCode)
    {
        try
        {
            var (userId, _) = GetCurrentUserOrThrow();
            var room = _roomManager.GetRoomOrThrow(roomCode);

            var (snapshot, remainingSeconds, mapNodes) = await room.GetSyncDataAsync(userId);

            // İnternet kopup geri geldiğinde SignalR yeni ConnectionId atar;
            // oyuncuyu oda yayın grubuna tekrar dahil etmezsek sonraki turları kaçırır!
            await Groups.AddToGroupAsync(Context.ConnectionId, room.RoomCode);

            await Clients.Caller.SyncGameState(snapshot, remainingSeconds, mapNodes);
        }
        catch (Exception ex)
        {
            await NotifyAndThrowAsync("SYNC_STATE_FAILED", ex);
            throw;
        }
    }


    // v1.1 Faz 2 joker sözleşmesi
    public async Task UseJokerAsync(string roomCode, JokerType jokerType, string? targetUserId)
    {
        await Clients.Caller.ErrorOccurred("NOT_SUPPORTED", "Joker mekaniği henüz aktif değil.");
    }

    private (string UserId, string DisplayName) GetCurrentUserOrThrow()
    {
        var userId = Context.UserIdentifier;
        if (string.IsNullOrWhiteSpace(userId))
            throw new UnauthorizedAccessException("Geçerli kullanıcı kimliği bulunamadı.");

        var displayName = Context.User?.Identity?.Name ?? "Oyuncu";
        return (userId, displayName);
    }

    private async Task NotifyAndThrowAsync(string errorCode, Exception ex)
    {
        await Clients.Caller.ErrorOccurred(errorCode, ex.Message);
        throw new HubException(ex.Message);
    }
}

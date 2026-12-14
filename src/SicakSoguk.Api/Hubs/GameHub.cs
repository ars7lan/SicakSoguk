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
    private readonly RateLimiterService _rateLimiter;

    public GameHub(RoomManagerService roomManager, RateLimiterService rateLimiter)
    {
        _roomManager = roomManager;
        _rateLimiter = rateLimiter;
    }

    public async Task<RoomSnapshotDto> CreateRoomAsync(RoomSettingsDto settings)
    {
        try
        {
            var (userId, displayName) = GetCurrentUserOrThrow();
            await _rateLimiter.EnsureAllowedAsync($"rl:create_room:{userId}", maxRequests: 5, windowSeconds: 60);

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
            await _rateLimiter.EnsureAllowedAsync($"rl:join_room:{userId}", maxRequests: 10, windowSeconds: 60);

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

    public async Task<RoomSnapshotDto> RemovePlayerAsync(string roomCode, string targetUserId)
    {
        try
        {
            var (userId, _) = GetCurrentUserOrThrow();
            await _rateLimiter.EnsureAllowedAsync($"rl:remove_player:{userId}", maxRequests: 10, windowSeconds: 30);

            return await _roomManager.RemovePlayerFromRoomAsync(roomCode, userId, targetUserId);
        }
        catch (Exception ex)
        {
            await NotifyAndThrowAsync("REMOVE_PLAYER_FAILED", ex);
            throw;
        }
    }

    public async Task<RoomSnapshotDto> AddBotAsync(string roomCode)
    {
        try
        {
            var (userId, _) = GetCurrentUserOrThrow();
            await _rateLimiter.EnsureAllowedAsync($"rl:add_bot:{userId}", maxRequests: 6, windowSeconds: 30);

            return await _roomManager.AddBotToRoomAsync(roomCode, userId);
        }
        catch (Exception ex)
        {
            await NotifyAndThrowAsync("ADD_BOT_FAILED", ex);
            throw;
        }
    }

    public async Task StartGameAsync(string roomCode)
    {
        try
        {
            var (userId, _) = GetCurrentUserOrThrow();
            await _rateLimiter.EnsureAllowedAsync($"rl:start_game:{userId}", maxRequests: 5, windowSeconds: 30);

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
            await _rateLimiter.EnsureAllowedAsync($"rl:lock_move:{userId}", maxRequests: 10, windowSeconds: 10);

            var room = _roomManager.GetRoomOrThrow(roomCode);
            await room.LockMoveAsync(userId, leafNodeId);
        }
        catch (Exception ex)
        {
            await NotifyAndThrowAsync("LOCK_MOVE_FAILED", ex);
            throw;
        }
    }

    public async Task SendChatAsync(string roomCode, string content)
    {
        try
        {
            var (userId, _) = GetCurrentUserOrThrow();
            await _rateLimiter.EnsureAllowedAsync($"rl:chat:{userId}", maxRequests: 5, windowSeconds: 10);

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
            await _rateLimiter.EnsureAllowedAsync($"rl:sync:{userId}", maxRequests: 6, windowSeconds: 10);

            var room = _roomManager.GetRoomOrThrow(roomCode);
            var (snapshot, remainingSeconds, mapNodes) = await room.GetSyncDataAsync(userId);

            await Groups.AddToGroupAsync(Context.ConnectionId, room.RoomCode);
            await Clients.Caller.SyncGameState(snapshot, remainingSeconds, mapNodes);
        }
        catch (Exception ex)
        {
            await NotifyAndThrowAsync("SYNC_STATE_FAILED", ex);
            throw;
        }
    }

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

    private async Task NotifyAndThrowAsync(string defaultErrorCode, Exception ex)
    {
        string code = ex is RateLimitExceededException ? "RATE_LIMITED" : defaultErrorCode;
        await Clients.Caller.ErrorOccurred(code, ex.Message);
        throw new HubException(ex.Message);
    }
}

using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using SicakSoguk.Api.Data;
using SicakSoguk.Api.Data.Entities;
using SicakSoguk.Api.Engine;
using SicakSoguk.Api.Hubs;
using SicakSoguk.Shared;
using SicakSoguk.Shared.Contracts;

namespace SicakSoguk.Api.Services;

public sealed class RoomManagerService
{
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private readonly ConcurrentDictionary<string, GameRoomInstance> _rooms = new(StringComparer.OrdinalIgnoreCase);
    private readonly MapCatalogService _catalog;
    private readonly LcaEngine _lcaEngine;
    private readonly SmartBotEngine _botEngine;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHubContext<GameHub, IGameClient> _hubContext;

    public RoomManagerService(
        MapCatalogService catalog,
        LcaEngine lcaEngine,
        SmartBotEngine botEngine,
        IServiceScopeFactory scopeFactory,
        IHubContext<GameHub, IGameClient> hubContext)
    {
        _catalog = catalog;
        _lcaEngine = lcaEngine;
        _botEngine = botEngine;
        _scopeFactory = scopeFactory;
        _hubContext = hubContext;
    }

    public async Task<RoomSnapshotDto> CreateRoomAsync(string hostUserId, string hostDisplayName, RoomSettingsDto settings)
    {
        if (!GameConstants.RoundDurations.Contains(settings.RoundDurationSeconds))
            throw new ArgumentException("Tur süresi yalnızca 10, 15 veya 20 saniye olabilir.");

        GameRoomInstance room;
        string code;

        do
        {
            code = GenerateRoomCode();
            room = new GameRoomInstance(code, settings, _catalog, _lcaEngine, _botEngine);
        } while (!_rooms.TryAdd(code, room));

        WireRoomEvents(room);

        return await room.AddPlayerAsync(hostUserId, hostDisplayName);
    }

    public async Task<RoomSnapshotDto> JoinRoomAsync(string roomCode, string userId, string displayName)
    {
        var room = GetRoomOrThrow(roomCode);
        return await room.AddPlayerAsync(userId, displayName);
    }

    public async Task<RoomSnapshotDto> RemovePlayerFromRoomAsync(string roomCode, string requesterUserId, string targetUserId)
    {
        var room = GetRoomOrThrow(roomCode);
        return await room.RemovePlayerAsync(requesterUserId, targetUserId);
    }

    public async Task<RoomSnapshotDto> AddBotToRoomAsync(string roomCode, string requesterUserId)
    {
        var room = GetRoomOrThrow(roomCode);
        return await room.AddBotAsync(requesterUserId);
    }

    public async Task<RoomSnapshotDto> StartGameAsync(string roomCode, string requesterUserId)
    {
        var room = GetRoomOrThrow(roomCode);
        var humanPlayerIds = await room.ValidateAndGetHumanPlayerIdsAsync(requesterUserId);

        using var scope = _scopeFactory.CreateScope();
        var walletService = scope.ServiceProvider.GetRequiredService<WalletService>();

        var consumedUserIds = new List<Guid>();
        foreach (var idStr in humanPlayerIds)
        {
            if (!Guid.TryParse(idStr, out var userGuid))
                continue;

            bool consumed = await walletService.TryConsumeTicketAsync(userGuid);
            if (!consumed)
            {
                foreach (var rollbackId in consumedUserIds)
                {
                    await walletService.RefundTicketAsync(rollbackId);
                }
                throw new InvalidOperationException("Odadaki oyunculardan birinin maç bileti yetersiz.");
            }

            consumedUserIds.Add(userGuid);
        }

        try
        {
            return await room.StartGameAsync(requesterUserId);
        }
        catch
        {
            foreach (var rollbackId in consumedUserIds)
            {
                await walletService.RefundTicketAsync(rollbackId);
            }
            throw;
        }
    }

    public GameRoomInstance GetRoomOrThrow(string roomCode)
    {
        if (string.IsNullOrWhiteSpace(roomCode) || !_rooms.TryGetValue(roomCode.Trim(), out var room))
            throw new KeyNotFoundException($"'{roomCode}' kodlu oda bulunamadı.");

        return room;
    }

    public async Task RemoveRoomAsync(string roomCode)
    {
        if (_rooms.TryRemove(roomCode.Trim(), out var room))
        {
            await room.DisposeAsync();
        }
    }

    private void WireRoomEvents(GameRoomInstance room)
    {
        room.OnRoomUpdated = async (code, snapshot) =>
        {
            await _hubContext.Clients.Group(code).RoomUpdated(snapshot);
        };

        room.OnRoundStarted = async (code, roundNumber, durationSeconds, mapNodes) =>
        {
            await _hubContext.Clients.Group(code).RoundStarted(roundNumber, durationSeconds, mapNodes);
        };

        room.OnPlayerLockedMove = async (code, userId) =>
        {
            await _hubContext.Clients.Group(code).PlayerLockedMove(userId);
        };

        room.OnRoundFinalized = async (_, personalizedReveals, isGameOver, secretLeafId) =>
        {
            foreach (var (viewerUserId, revealDto) in personalizedReveals)
            {
                if (isGameOver)
                {
                    await _hubContext.Clients.User(viewerUserId).GameFinished(revealDto, secretLeafId);
                }
                else
                {
                    await _hubContext.Clients.User(viewerUserId).RoundEnded(revealDto);
                }
            }
        };

        room.OnChatMessageSent = async (code, message) =>
        {
            await _hubContext.Clients.Group(code).ReceiveChatMessage(message);
        };

        room.OnMatchCompleted = HandleMatchCompletedAsync;
    }

    private async Task HandleMatchCompletedAsync(MatchCompletedEvent completed)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        db.MatchHistories.Add(new MatchHistory
        {
            RoomCode = completed.RoomCode,
            Difficulty = completed.Difficulty,
            Mode = completed.Mode,
            SecretLeafId = completed.SecretLeafId,
            WinnerUserId = completed.WinnerUserId,
            DurationSeconds = completed.DurationSeconds,
            PlayedAtUtc = DateTimeOffset.UtcNow
        });

        await db.SaveChangesAsync();
        await RemoveRoomAsync(completed.RoomCode);
    }

    private static string GenerateRoomCode()
    {
        Span<char> buffer = stackalloc char[GameConstants.RoomCodeLength];
        for (int i = 0; i < buffer.Length; i++)
        {
            buffer[i] = CodeAlphabet[Random.Shared.Next(CodeAlphabet.Length)];
        }
        return new string(buffer);
    }
}

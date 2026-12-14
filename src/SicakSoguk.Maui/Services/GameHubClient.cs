using Microsoft.AspNetCore.SignalR.Client;
using SicakSoguk.Shared;
using SicakSoguk.Shared.Contracts;

namespace SicakSoguk.Maui.Services;

public sealed class GameHubClient : IAsyncDisposable
{
    private readonly ApiService _apiService;
    private readonly SessionState _session;
    private readonly SemaphoreSlim _connectLock = new(1, 1);

    private HubConnection? _connection;
    private string? _activeRoomCode;

    public GameHubClient(ApiService apiService, SessionState session)
    {
        _apiService = apiService;
        _session = session;
    }

    public bool IsConnected => _connection?.State == HubConnectionState.Connected;

    public event Action<RoomSnapshotDto>? RoomUpdated;
    public event Action<int, int, IReadOnlyList<MapNodeDto>>? RoundStarted;
    public event Action<string>? PlayerLockedMove;
    public event Action<RoundRevealDto>? RoundEnded;
    public event Action<RoundRevealDto, string>? GameFinished;
    public event Action<ChatMessageDto>? ChatMessageReceived;
    public event Action<string, string?, JokerType>? JokerApplied;
    public event Action<RoomSnapshotDto, int, IReadOnlyList<MapNodeDto>>? GameStateSynced;
    public event Action<string, string>? ErrorOccurred;

    public async Task EnsureConnectedAsync(CancellationToken ct = default)
    {
        if (!await _apiService.EnsureAuthenticatedAsync(ct: ct))
            throw new InvalidOperationException("SignalR bağlantısı için oturum açılamadı.");

        await _connectLock.WaitAsync(ct);
        try
        {
            if (_connection is not null && _connection.State == HubConnectionState.Connected)
                return;

            if (_connection is null)
            {
                var hubUrl = $"{_apiService.BaseUrl}/hubs/game";
                _connection = new HubConnectionBuilder()
                    .WithUrl(hubUrl, options =>
                    {
                        options.AccessTokenProvider = () => Task.FromResult(_session.JwtToken);
                    })
                    .WithAutomaticReconnect()
                    .Build();

                _connection.Reconnected += OnReconnectedAsync;
                RegisterHandlers(_connection);
            }

            if (_connection.State == HubConnectionState.Disconnected)
            {
                await _connection.StartAsync(ct);
            }
        }
        finally
        {
            _connectLock.Release();
        }
    }

    public async Task<RoomSnapshotDto> RemovePlayerAsync(string roomCode, string targetUserId, CancellationToken ct = default)
    {
        _activeRoomCode = roomCode;
        await EnsureConnectedAsync(ct);
        return await _connection!.InvokeAsync<RoomSnapshotDto>(nameof(IGameServer.RemovePlayerAsync), roomCode, targetUserId, ct);
    }

    public async Task<RoomSnapshotDto> AddBotAsync(string roomCode, CancellationToken ct = default)
    {
        _activeRoomCode = roomCode;
        await EnsureConnectedAsync(ct);
        return await _connection!.InvokeAsync<RoomSnapshotDto>(nameof(IGameServer.AddBotAsync), roomCode, ct);
    }

    public async Task StartGameAsync(string roomCode, CancellationToken ct = default)
    {
        _activeRoomCode = roomCode;
        await EnsureConnectedAsync(ct);
        await _connection!.InvokeAsync(nameof(IGameServer.StartGameAsync), roomCode, ct);
    }

    public async Task LockMoveAsync(string roomCode, string leafNodeId, CancellationToken ct = default)
    {
        _activeRoomCode = roomCode;
        await EnsureConnectedAsync(ct);
        await _connection!.InvokeAsync(nameof(IGameServer.LockMoveAsync), roomCode, leafNodeId, ct);
    }

    public async Task UseJokerAsync(string roomCode, JokerType jokerType, string? targetUserId, CancellationToken ct = default)
    {
        _activeRoomCode = roomCode;
        await EnsureConnectedAsync(ct);
        await _connection!.InvokeAsync(nameof(IGameServer.UseJokerAsync), roomCode, jokerType, targetUserId, ct);
    }

    public async Task SendChatAsync(string roomCode, string content, CancellationToken ct = default)
    {
        _activeRoomCode = roomCode;
        await EnsureConnectedAsync(ct);
        await _connection!.InvokeAsync(nameof(IGameServer.SendChatAsync), roomCode, content, ct);
    }

    public async Task RequestSyncAsync(string roomCode, CancellationToken ct = default)
    {
        _activeRoomCode = roomCode;
        await EnsureConnectedAsync(ct);
        await _connection!.InvokeAsync(nameof(IGameServer.RequestSyncAsync), roomCode, ct);
    }

    public async Task DisconnectAsync()
    {
        _activeRoomCode = null;
        if (_connection is null)
            return;

        await _connectLock.WaitAsync();
        try
        {
            if (_connection is not null)
            {
                _connection.Reconnected -= OnReconnectedAsync;
                await _connection.StopAsync();
                await _connection.DisposeAsync();
                _connection = null;
            }
        }
        finally
        {
            _connectLock.Release();
        }
    }

    private async Task OnReconnectedAsync(string? connectionId)
    {
        var code = _activeRoomCode;
        if (string.IsNullOrWhiteSpace(code))
            return;

        try
        {
            await RequestSyncAsync(code);
        }
        catch
        {
            // Bir sonraki senkronizasyon denemesinde toparlanır
        }
    }

    private void RegisterHandlers(HubConnection connection)
    {
        connection.On<RoomSnapshotDto>(
            nameof(IGameClient.RoomUpdated),
            snapshot => RoomUpdated?.Invoke(snapshot));

        connection.On<int, int, IReadOnlyList<MapNodeDto>>(
            nameof(IGameClient.RoundStarted),
            (roundNumber, durationSeconds, mapNodes) => RoundStarted?.Invoke(roundNumber, durationSeconds, mapNodes));

        connection.On<string>(
            nameof(IGameClient.PlayerLockedMove),
            userId => PlayerLockedMove?.Invoke(userId));

        connection.On<RoundRevealDto>(
            nameof(IGameClient.RoundEnded),
            reveal => RoundEnded?.Invoke(reveal));

        connection.On<RoundRevealDto, string>(
            nameof(IGameClient.GameFinished),
            (finalReveal, secretLeafId) => GameFinished?.Invoke(finalReveal, secretLeafId));

        connection.On<ChatMessageDto>(
            nameof(IGameClient.ReceiveChatMessage),
            message => ChatMessageReceived?.Invoke(message));

        connection.On<string, string?, JokerType>(
            nameof(IGameClient.JokerApplied),
            (sourceUserId, targetUserId, jokerType) => JokerApplied?.Invoke(sourceUserId, targetUserId, jokerType));

        connection.On<RoomSnapshotDto, int, IReadOnlyList<MapNodeDto>>(
            nameof(IGameClient.SyncGameState),
            (snapshot, remainingSeconds, mapNodes) => GameStateSynced?.Invoke(snapshot, remainingSeconds, mapNodes));

        connection.On<string, string>(
            nameof(IGameClient.ErrorOccurred),
            (errorCode, message) => ErrorOccurred?.Invoke(errorCode, message));
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync();
        _connectLock.Dispose();
    }
}

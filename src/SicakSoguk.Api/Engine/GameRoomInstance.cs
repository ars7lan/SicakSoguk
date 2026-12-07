using SicakSoguk.Api.Services;
using SicakSoguk.Shared;
using SicakSoguk.Shared.Contracts;

namespace SicakSoguk.Api.Engine;

public sealed class RoomPlayerSession
{
    public required string UserId { get; init; }
    public required string DisplayName { get; init; }
    public bool IsHost { get; set; }
    public bool IsBot { get; init; }
    public bool IsReady { get; set; } = true;
    public int TotalScore { get; set; }
    public string? CurrentMoveLeafId { get; set; }
    public DateTimeOffset? LockedAtUtc { get; set; }
}

public sealed class GameRoomInstance : IAsyncDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly Dictionary<string, RoomPlayerSession> _players = new();
    private readonly MapCatalogService _catalog;
    private readonly LcaEngine _lcaEngine;

    private string _secretLeafId = string.Empty;
    private DateTimeOffset _roundEndsAtUtc;
    private CancellationTokenSource? _roundTimerCts;

    // Faz 2'de SignalR Hub'ın abone olacağı gerçek zamanlı olay kancaları
    public Func<string, RoomSnapshotDto, Task>? OnRoomUpdated { get; set; }
    public Func<string, int, int, IReadOnlyList<MapNodeDto>, Task>? OnRoundStarted { get; set; }
    public Func<string, string, Task>? OnPlayerLockedMove { get; set; }
    public Func<string, IReadOnlyDictionary<string, RoundRevealDto>, bool, string, Task>? OnRoundFinalized { get; set; }

    public string RoomCode { get; }
    public RoomSettingsDto Settings { get; }
    public RoomState State { get; private set; } = RoomState.WaitingInLobby;
    public int CurrentRound { get; private set; }
    public int TotalRounds { get; private set; }

    public GameRoomInstance(
        string roomCode,
        RoomSettingsDto settings,
        MapCatalogService catalog,
        LcaEngine lcaEngine)
    {
        RoomCode = roomCode;
        Settings = settings;
        _catalog = catalog;
        _lcaEngine = lcaEngine;
        TotalRounds = GameConstants.MaxRounds[settings.Difficulty];
    }

    public async Task<RoomSnapshotDto> AddPlayerAsync(string userId, string displayName, bool isBot = false)
    {
        await _lock.WaitAsync();
        try
        {
            if (State != RoomState.WaitingInLobby)
                throw new InvalidOperationException("Maç başladıktan sonra odaya katılınamaz.");

            if (_players.Count >= GameConstants.MaxPlayers)
                throw new InvalidOperationException("Oda maksimum oyuncu kapasitesine ulaştı.");

            if (!_players.ContainsKey(userId))
            {
                bool isFirstPlayer = _players.Count == 0;
                _players[userId] = new RoomPlayerSession
                {
                    UserId = userId,
                    DisplayName = displayName,
                    IsHost = isFirstPlayer,
                    IsBot = isBot,
                    IsReady = true
                };
            }

            var snapshot = BuildSnapshotInternal();
            if (OnRoomUpdated is not null)
                await OnRoomUpdated(RoomCode, snapshot);

            return snapshot;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<RoomSnapshotDto> StartGameAsync(string requesterUserId)
    {
        await _lock.WaitAsync();
        try
        {
            if (State != RoomState.WaitingInLobby)
                throw new InvalidOperationException("Oyun zaten başlatılmış.");

            if (!_players.TryGetValue(requesterUserId, out var requester) || !requester.IsHost)
                throw new UnauthorizedAccessException("Oyunu yalnızca oda kurucusu başlatabilir.");

            if (_players.Count < GameConstants.MinPlayers)
                throw new InvalidOperationException($"Başlamak için en az {GameConstants.MinPlayers} oyuncu gerekir.");

            // Gizli hedef sunucu RAM'inde seçilir, maç bitene kadar dışarı sızmaz
            _secretLeafId = _catalog.PickRandomSecretLeaf(Settings.Difficulty);
            CurrentRound = 0;

            await StartNextRoundInternalAsync();
            return BuildSnapshotInternal();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<RoundRevealDto?> LockMoveAsync(string userId, string leafNodeId)
    {
        await _lock.WaitAsync();
        try
        {
            if (State != RoomState.RoundActive)
                throw new InvalidOperationException("Şu an aktif bir tur oynanmıyor.");

            if (!_players.TryGetValue(userId, out var player))
                throw new InvalidOperationException("Bu odanın oyuncusu değilsiniz.");

            if (player.CurrentMoveLeafId is not null)
                throw new InvalidOperationException("Bu turdaki hamlenizi zaten kilitlediniz.");

            if (!_catalog.IsValidLeaf(Settings.Difficulty, leafNodeId))
                throw new ArgumentException("Geçersiz veya yaprak olmayan düğüm seçildi.");

            player.CurrentMoveLeafId = leafNodeId;
            player.LockedAtUtc = DateTimeOffset.UtcNow;

            if (OnPlayerLockedMove is not null)
                await OnPlayerLockedMove(RoomCode, userId);

            // Tüm oyuncular hamlesini kilitlediyse sayacı beklemeden turu bitir
            bool allLocked = _players.Values.All(p => p.CurrentMoveLeafId is not null);
            if (allLocked)
            {
                _roundTimerCts?.Cancel();
                var reveals = await FinalizeRoundInternalAsync();
                return reveals[userId];
            }

            return null;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<RoomSnapshotDto> AdvanceToNextRoundAsync(string requesterUserId)
    {
        await _lock.WaitAsync();
        try
        {
            if (State != RoomState.RoundReveal)
                throw new InvalidOperationException("Oda şu an yeni tura geçmeye hazır değil.");

            if (!_players.TryGetValue(requesterUserId, out var requester) || !requester.IsHost)
                throw new UnauthorizedAccessException("Yeni turu yalnızca oda kurucusu başlatabilir.");

            await StartNextRoundInternalAsync();
            return BuildSnapshotInternal();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<(RoomSnapshotDto Snapshot, int RemainingSeconds)> GetStateAsync()
    {
        await _lock.WaitAsync();
        try
        {
            int remaining = State == RoomState.RoundActive
                ? Math.Max(0, (int)Math.Ceiling((_roundEndsAtUtc - DateTimeOffset.UtcNow).TotalSeconds))
                : 0;

            return (BuildSnapshotInternal(), remaining);
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task StartNextRoundInternalAsync()
    {
        CurrentRound++;
        State = RoomState.RoundActive;

        foreach (var p in _players.Values)
        {
            p.CurrentMoveLeafId = null;
            p.LockedAtUtc = null;
        }

        _roundEndsAtUtc = DateTimeOffset.UtcNow.AddSeconds(Settings.RoundDurationSeconds);

        _roundTimerCts?.Cancel();
        _roundTimerCts?.Dispose();
        _roundTimerCts = new CancellationTokenSource();

        int roundSnapshot = CurrentRound;
        var token = _roundTimerCts.Token;

        // Arka planda bu tur için bağımsız PeriodicTimer başlat
        _ = RunRoundTimerAsync(roundSnapshot, token);

        if (OnRoundStarted is not null)
        {
            var mapNodes = _catalog.GetLocalizedMap(Settings.Difficulty, "tr");
            await OnRoundStarted(RoomCode, CurrentRound, Settings.RoundDurationSeconds, mapNodes);
        }
    }

    private async Task RunRoundTimerAsync(int roundNumber, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                // Ağ gecikmesi için 300 ms tolerans (GracePeriodMs) ekle
                var deadlineWithGrace = _roundEndsAtUtc.AddMilliseconds(GameConstants.GracePeriodMs);
                if (DateTimeOffset.UtcNow >= deadlineWithGrace)
                {
                    await HandleTimerExpiredAsync(roundNumber);
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Oyuncular erken kilitlediği için sayaç temiz şekilde durduruldu
        }
    }

    private async Task HandleTimerExpiredAsync(int roundNumber)
    {
        await _lock.WaitAsync();
        try
        {
            // Yarış durumu koruması: Tur zaten bitmişse ikinci kez kapatma
            if (State != RoomState.RoundActive || CurrentRound != roundNumber)
                return;

            await FinalizeRoundInternalAsync();
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<Dictionary<string, RoundRevealDto>> FinalizeRoundInternalAsync()
    {
        int remainingSeconds = Math.Max(0, (int)Math.Ceiling((_roundEndsAtUtc - DateTimeOffset.UtcNow).TotalSeconds));
        bool targetFound = false;

        var rawEvaluations = new Dictionary<string, (string TopCategoryId, string? LeafId, Temperature? Temp, int RoundPoints)>();

        foreach (var player in _players.Values)
        {
            if (player.CurrentMoveLeafId is null)
            {
                rawEvaluations[player.UserId] = ("none", null, null, 0);
                continue;
            }

            var eval = _lcaEngine.Evaluate(Settings.Difficulty, _secretLeafId, player.CurrentMoveLeafId);
            int points = Scoring.PointsFor(eval.Temperature, remainingSeconds);
            player.TotalScore += points;

            if (eval.Temperature == Temperature.Exact)
                targetFound = true;

            rawEvaluations[player.UserId] = (eval.TopCategoryId, player.CurrentMoveLeafId, eval.Temperature, points);
        }

        bool isGameOver = targetFound || CurrentRound >= TotalRounds;
        State = isGameOver ? RoomState.GameOver : RoomState.RoundReveal;

        // Her oyuncu için kişiselleştirilmiş (blöf korumalı) sonuç paketi üret
        var personalizedReveals = new Dictionary<string, RoundRevealDto>();
        foreach (var viewer in _players.Values)
        {
            var results = _players.Values.Select(target =>
            {
                var data = rawEvaluations[target.UserId];
                bool showSecretDetails = target.UserId == viewer.UserId || Settings.OpenTemperatureMode || isGameOver;

                return new PlayerRevealDto(
                    UserId: target.UserId,
                    DisplayName: target.DisplayName,
                    TopCategoryId: data.TopCategoryId,
                    SelectedLeafId: showSecretDetails ? data.LeafId : null,
                    Temperature: showSecretDetails ? data.Temp : null,
                    RoundPoints: data.RoundPoints,
                    TotalScore: target.TotalScore);
            }).ToList();

            personalizedReveals[viewer.UserId] = new RoundRevealDto(CurrentRound, results, targetFound);
        }

        if (OnRoundFinalized is not null)
        {
            await OnRoundFinalized(RoomCode, personalizedReveals, isGameOver, isGameOver ? _secretLeafId : string.Empty);
        }

        return personalizedReveals;
    }

    private RoomSnapshotDto BuildSnapshotInternal()
    {
        var playerDtos = _players.Values
            .Select(p => new PlayerLobbyDto(p.UserId, p.DisplayName, p.IsHost, p.IsBot, p.IsReady))
            .ToList();

        return new RoomSnapshotDto(RoomCode, State, Settings, CurrentRound, TotalRounds, playerDtos);
    }

    public async ValueTask DisposeAsync()
    {
        _roundTimerCts?.Cancel();
        _roundTimerCts?.Dispose();
        _lock.Dispose();
        await Task.CompletedTask;
    }
}

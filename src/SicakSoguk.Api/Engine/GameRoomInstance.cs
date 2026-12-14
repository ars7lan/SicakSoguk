using SicakSoguk.Api.Services;
using SicakSoguk.Shared;
using SicakSoguk.Shared.Contracts;

namespace SicakSoguk.Api.Engine;

public sealed record MatchCompletedEvent(
    string RoomCode,
    Difficulty Difficulty,
    RoomMode Mode,
    string SecretLeafId,
    Guid? WinnerUserId,
    int DurationSeconds);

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
    public List<BotMoveRecord> BotHistory { get; } = new();
}

public sealed class GameRoomInstance : IAsyncDisposable
{
    private static readonly string[] BotNames = ["Bot Arda", "Bot Ece", "Bot Kaan", "Bot Selin"];

    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly Dictionary<string, RoomPlayerSession> _players = new();
    private readonly MapCatalogService _catalog;
    private readonly LcaEngine _lcaEngine;
    private readonly SmartBotEngine _botEngine;

    private string _secretLeafId = string.Empty;
    private DateTimeOffset _matchStartedAtUtc;
    private DateTimeOffset _roundEndsAtUtc;
    private CancellationTokenSource? _phaseTimerCts;

    // Gerçek zamanlı olay kancaları
    public Func<string, RoomSnapshotDto, Task>? OnRoomUpdated { get; set; }
    public Func<string, int, int, IReadOnlyList<MapNodeDto>, Task>? OnRoundStarted { get; set; }
    public Func<string, string, Task>? OnPlayerLockedMove { get; set; }
    public Func<string, IReadOnlyDictionary<string, RoundRevealDto>, bool, string, Task>? OnRoundFinalized { get; set; }
    public Func<MatchCompletedEvent, Task>? OnMatchCompleted { get; set; }
    public Func<string, ChatMessageDto, Task>? OnChatMessageSent { get; set; }

    public string RoomCode { get; }
    public RoomSettingsDto Settings { get; }
    public RoomState State { get; private set; } = RoomState.WaitingInLobby;
    public int CurrentRound { get; private set; }
    public int TotalRounds { get; private set; }

    public GameRoomInstance(
        string roomCode,
        RoomSettingsDto settings,
        MapCatalogService catalog,
        LcaEngine lcaEngine,
        SmartBotEngine botEngine)
    {
        RoomCode = roomCode;
        Settings = settings;
        _catalog = catalog;
        _lcaEngine = lcaEngine;
        _botEngine = botEngine;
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

    public async Task<RoomSnapshotDto> RemovePlayerAsync(string requesterUserId, string targetUserId)
    {
        await _lock.WaitAsync();
        try
        {
            if (State != RoomState.WaitingInLobby)
                throw new InvalidOperationException("Maç başladıktan sonra lobiden oyuncu çıkarılamaz.");

            if (!_players.TryGetValue(requesterUserId, out var requester) || !requester.IsHost)
                throw new UnauthorizedAccessException("Oyuncu veya botu yalnızca oda kurucusu çıkarabilir.");

            if (requesterUserId == targetUserId)
                throw new InvalidOperationException("Oda kurucusu kendisini çıkaramaz.");

            if (!_players.Remove(targetUserId))
                throw new KeyNotFoundException("Çıkarılmak istenen oyuncu odada bulunamadı.");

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

    public async Task<RoomSnapshotDto> AddBotAsync(string requesterUserId)
    {
        await _lock.WaitAsync();
        try
        {
            if (State != RoomState.WaitingInLobby)
                throw new InvalidOperationException("Maç başladıktan sonra odaya bot eklenemez.");

            if (!_players.TryGetValue(requesterUserId, out var requester) || !requester.IsHost)
                throw new UnauthorizedAccessException("Odaya botu yalnızca oda kurucusu ekleyebilir.");

            if (_players.Count >= GameConstants.MaxPlayers)
                throw new InvalidOperationException("Oda maksimum oyuncu kapasitesine ulaştı.");

            var usedNames = _players.Values
                .Select(p => p.DisplayName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            string botName = BotNames.FirstOrDefault(n => !usedNames.Contains(n))
                ?? $"Bot #{_players.Count + 1}";

            string botId = $"bot_{Guid.NewGuid():N}";
            _players[botId] = new RoomPlayerSession
            {
                UserId = botId,
                DisplayName = botName,
                IsHost = false,
                IsBot = true,
                IsReady = true
            };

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

    public async Task<IReadOnlyList<string>> ValidateAndGetHumanPlayerIdsAsync(string requesterUserId)
    {
        await _lock.WaitAsync();
        try
        {
            ValidateCanStartInternal(requesterUserId);
            return _players.Values
                .Where(p => !p.IsBot)
                .Select(p => p.UserId)
                .ToList();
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
            ValidateCanStartInternal(requesterUserId);

            _secretLeafId = _catalog.PickRandomSecretLeaf(Settings.Difficulty);
            _matchStartedAtUtc = DateTimeOffset.UtcNow;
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

            bool allLocked = _players.Values.All(p => p.CurrentMoveLeafId is not null);
            if (allLocked)
            {
                _phaseTimerCts?.Cancel();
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

    public async Task SendChatAsync(string userId, string content)
    {
        if (string.IsNullOrWhiteSpace(content))
            throw new ArgumentException("Boş mesaj gönderilemez.");

        string sanitized = new string(content.Trim().Where(c => !char.IsControl(c)).ToArray());
        if (sanitized.Length == 0)
            throw new ArgumentException("Geçersiz mesaj içeriği.");

        if (sanitized.Length > GameConstants.MaxChatMessageLength)
            sanitized = sanitized[..GameConstants.MaxChatMessageLength];

        await _lock.WaitAsync();
        try
        {
            if (State == RoomState.GameOver)
                throw new InvalidOperationException("Bitmiş bir maçın odasına mesaj gönderilemez.");

            if (!_players.TryGetValue(userId, out var sender))
                throw new UnauthorizedAccessException("Bu odaya mesaj gönderme yetkiniz yok.");

            var message = new ChatMessageDto(
                MessageId: Guid.NewGuid().ToString("N"),
                SenderId: sender.UserId,
                SenderName: sender.DisplayName,
                Content: sanitized,
                SentAtUtc: DateTimeOffset.UtcNow);

            if (OnChatMessageSent is not null)
                await OnChatMessageSent(RoomCode, message);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<(RoomSnapshotDto Snapshot, int RemainingSeconds, IReadOnlyList<MapNodeDto> MapNodes)> GetSyncDataAsync(string userId)
    {
        await _lock.WaitAsync();
        try
        {
            if (!_players.ContainsKey(userId))
                throw new UnauthorizedAccessException("Bu odanın oyuncusu değilsiniz.");

            int remaining = State == RoomState.RoundActive
                ? Math.Max(0, (int)Math.Ceiling((_roundEndsAtUtc - DateTimeOffset.UtcNow).TotalSeconds))
                : 0;

            IReadOnlyList<MapNodeDto> mapNodes = State == RoomState.WaitingInLobby
                ? Array.Empty<MapNodeDto>()
                : _catalog.GetLocalizedMap(Settings.Difficulty, "tr");

            return (BuildSnapshotInternal(), remaining, mapNodes);
        }
        finally
        {
            _lock.Release();
        }
    }

    private void ValidateCanStartInternal(string requesterUserId)
    {
        if (State != RoomState.WaitingInLobby)
            throw new InvalidOperationException("Oyun zaten başlatılmış.");

        if (!_players.TryGetValue(requesterUserId, out var requester) || !requester.IsHost)
            throw new UnauthorizedAccessException("Oyunu yalnızca oda kurucusu başlatabilir.");

        if (_players.Count < GameConstants.MinPlayers)
            throw new InvalidOperationException($"Başlamak için en az {GameConstants.MinPlayers} oyuncu gerekir.");
    }

    private CancellationToken ResetPhaseTimerToken()
    {
        _phaseTimerCts?.Cancel();
        _phaseTimerCts?.Dispose();
        _phaseTimerCts = new CancellationTokenSource();
        return _phaseTimerCts.Token;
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

        int roundSnapshot = CurrentRound;
        var token = ResetPhaseTimerToken();

        _ = RunRoundTimerAsync(roundSnapshot, token);

        // Odadaki her bot için bağımsız düşünme sayacı başlat
        foreach (var bot in _players.Values.Where(p => p.IsBot))
        {
            _ = RunBotTurnAsync(bot.UserId, roundSnapshot, token);
        }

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
            // Tur erken bittiği için sayaç temiz şekilde durduruldu
        }
    }

    private async Task HandleTimerExpiredAsync(int roundNumber)
    {
        await _lock.WaitAsync();
        try
        {
            if (State != RoomState.RoundActive || CurrentRound != roundNumber)
                return;

            await FinalizeRoundInternalAsync();
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task RunBotTurnAsync(string botUserId, int roundNumber, CancellationToken ct)
    {
        try
        {
            // İnsansı düşünme süresi (1.8 sn - 6.5 sn arası)
            int maxAllowedMs = Math.Max(2000, (Settings.RoundDurationSeconds - 2) * 1000);
            int delayMs = Random.Shared.Next(1800, Math.Min(6500, maxAllowedMs) + 1);
            await Task.Delay(delayMs, ct);

            string chosenLeafId;
            await _lock.WaitAsync(ct);
            try
            {
                if (State != RoomState.RoundActive || CurrentRound != roundNumber)
                    return;

                if (!_players.TryGetValue(botUserId, out var bot) || bot.CurrentMoveLeafId is not null)
                    return;

                chosenLeafId = _botEngine.ChooseNextLeaf(Settings.Difficulty, bot.BotHistory);
            }
            finally
            {
                _lock.Release();
            }

            await LockMoveAsync(botUserId, chosenLeafId);
        }
        catch (OperationCanceledException)
        {
            // Tur erken kapandıysa bot hamlesi iptal edilir
        }
        catch (InvalidOperationException)
        {
            // Tur durumu değiştiyse sessizce çık
        }
    }

    private async Task RunAutoAdvanceTimerAsync(int finishedRoundNumber, CancellationToken ct)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(GameConstants.RevealDurationSeconds), ct);

            await _lock.WaitAsync(ct);
            try
            {
                if (State != RoomState.RoundReveal || CurrentRound != finishedRoundNumber)
                    return;

                await StartNextRoundInternalAsync();
            }
            finally
            {
                _lock.Release();
            }
        }
        catch (OperationCanceledException)
        {
            // Host manuel ilerletti veya oda kapatıldı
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

            // Bot ise bu turun sonucunu kendi hafızasına ekle
            if (player.IsBot)
            {
                player.BotHistory.Add(new BotMoveRecord(player.CurrentMoveLeafId, eval.Temperature));
            }
        }

        bool isGameOver = targetFound || CurrentRound >= TotalRounds;
        State = isGameOver ? RoomState.GameOver : RoomState.RoundReveal;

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

        if (isGameOver)
        {
            _phaseTimerCts?.Cancel();

            var winnerSession = _players.Values
                .OrderByDescending(p => p.TotalScore)
                .FirstOrDefault();

            Guid? winnerGuid = winnerSession is not null && !winnerSession.IsBot && Guid.TryParse(winnerSession.UserId, out var parsed)
                ? parsed
                : null;

            int durationSeconds = Math.Max(1, (int)Math.Round((DateTimeOffset.UtcNow - _matchStartedAtUtc).TotalSeconds));

            if (OnMatchCompleted is not null)
            {
                await OnMatchCompleted(new MatchCompletedEvent(
                    RoomCode,
                    Settings.Difficulty,
                    Settings.Mode,
                    _secretLeafId,
                    winnerGuid,
                    durationSeconds));
            }
        }
        else
        {
            var token = ResetPhaseTimerToken();
            _ = RunAutoAdvanceTimerAsync(CurrentRound, token);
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
        _phaseTimerCts?.Cancel();
        _phaseTimerCts?.Dispose();
        _lock.Dispose();
        await Task.CompletedTask;
    }
}

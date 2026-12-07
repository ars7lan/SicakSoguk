namespace SicakSoguk.Shared.Contracts;

public sealed record RoomSettingsDto(
    Difficulty Difficulty,
    int RoundDurationSeconds,
    RoomMode Mode = RoomMode.ClassicBluff,
    bool OpenTemperatureMode = false,
    bool EnableLockedDoors = false,
    bool EnableWrongMovePenalty = false,
    bool EnableJokers = false,
    int MatchDurationSeconds = 180);

public sealed record PlayerLobbyDto(
    string UserId,
    string DisplayName,
    bool IsHost,
    bool IsBot,
    bool IsReady);

public sealed record RoomSnapshotDto(
    string RoomCode,
    RoomState State,
    RoomSettingsDto Settings,
    int CurrentRound,
    int TotalRounds,
    IReadOnlyList<PlayerLobbyDto> Players);

public sealed record PlayerRevealDto(
    string UserId,
    string DisplayName,
    string TopCategoryId,
    string? SelectedLeafId,
    Temperature? Temperature,
    int RoundPoints,
    int TotalScore,
    bool IsFakeSignalRevealed = false);

public sealed record RoundRevealDto(
    int RoundNumber,
    IReadOnlyList<PlayerRevealDto> PlayerResults,
    bool TargetFound);

public sealed record ChatMessageDto(
    string MessageId,
    string SenderId,
    string SenderName,
    string Content,
    DateTimeOffset SentAtUtc);

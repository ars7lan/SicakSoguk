namespace SicakSoguk.Shared;

public static class GameConstants
{
    public const int MinPlayers = 2;
    public const int MaxPlayers = 10;
    public static readonly int[] RoundDurations = { 10, 15, 20 };

    public static readonly Dictionary<Difficulty, int> MaxRounds = new()
    {
        [Difficulty.Easy] = 6,
        [Difficulty.Medium] = 8,
        [Difficulty.Hard] = 10,
        [Difficulty.ExtraHard] = 12
    };

    public const int FreeTicketsPerDay = 3;
    public const int RoomCodeLength = 4;
    public const int GracePeriodMs = 300;
    public const int ReconnectWindowSeconds = 12;
    public const int MaxChatLength = 140;
    public const int AfkRoundLimit = 2;
    public const int MaxJokersPerMatch = 2;
    public const int RevealDurationSeconds = 5;
    public const int MaxChatMessageLength = 160;


}

public enum Difficulty { Easy, Medium, Hard, ExtraHard }

public enum RoomMode { ClassicBluff, TimedRace, HardCoop }

public enum JokerType { Freeze, Exile, Misdirect }

public enum RoomState
{
    WaitingInLobby, RoundActive, RoundReveal, GameOver
}

public enum Temperature
{
    Ice, Cool, Warm, Hot, VeryHot, Exact
}

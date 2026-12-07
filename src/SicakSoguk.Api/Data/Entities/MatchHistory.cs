using SicakSoguk.Shared;

namespace SicakSoguk.Api.Data.Entities;

public sealed class MatchHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string RoomCode { get; set; } = string.Empty;
    public Difficulty Difficulty { get; set; }
    public RoomMode Mode { get; set; }
    public string SecretLeafId { get; set; } = string.Empty;
    public Guid? WinnerUserId { get; set; }
    public int DurationSeconds { get; set; }
    public DateTimeOffset PlayedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

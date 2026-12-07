using SicakSoguk.Shared;

namespace SicakSoguk.Api.Data.Entities;

public sealed class TicketWallet
{
    public Guid UserId { get; set; }
    public int TicketsRemaining { get; set; } = GameConstants.FreeTicketsPerDay;
    public DateOnly LastResetDateUtc { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);

    public UserProfile User { get; set; } = null!;
}

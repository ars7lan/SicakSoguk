namespace SicakSoguk.Api.Data.Entities;

public sealed class UserProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string DeviceId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string PreferredLocale { get; set; } = "tr";
    public bool IsVip { get; set; }
    public DateTimeOffset? VipExpiresAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    // Bire-bir ilişki (Navigation Property)
    public TicketWallet? Wallet { get; set; }
}

namespace SicakSoguk.Shared.Contracts;

public sealed record GuestLoginRequest(
    string DeviceId,
    string DisplayName,
    string PreferredLocale = "tr");

public sealed record WalletDto(
    int TicketsRemaining,
    bool IsVip,
    DateOnly LastResetDateUtc);

public sealed record AuthResponse(
    Guid UserId,
    string DisplayName,
    string AccessToken,
    WalletDto Wallet);

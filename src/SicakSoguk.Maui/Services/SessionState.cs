using SicakSoguk.Shared.Contracts;

namespace SicakSoguk.Maui.Services;

public sealed class SessionState
{
    public Guid UserId { get; private set; }
    public string UserIdString => UserId == Guid.Empty ? string.Empty : UserId.ToString();
    public string DisplayName { get; private set; } = "Fatih";
    public string? JwtToken { get; private set; }
    public WalletDto? Wallet { get; private set; }

    public bool IsAuthenticated => !string.IsNullOrWhiteSpace(JwtToken) && UserId != Guid.Empty;

    public void ApplyAuth(AuthResponse auth)
    {
        UserId = auth.UserId;
        DisplayName = auth.DisplayName;
        JwtToken = auth.AccessToken;
        Wallet = auth.Wallet;
    }

    public void UpdateWallet(WalletDto wallet)
    {
        Wallet = wallet;
    }

    public void Clear()
    {
        UserId = Guid.Empty;
        DisplayName = "Fatih";
        JwtToken = null;
        Wallet = null;
    }
}

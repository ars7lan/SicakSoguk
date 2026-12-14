using System.Net.Http.Headers;
using System.Net.Http.Json;
using SicakSoguk.Shared;
using SicakSoguk.Shared.Contracts;

namespace SicakSoguk.Maui.Services;

public sealed record RecentMatchSummary(
    string RoomCode,
    string WinnerLabel,
    DateTimeOffset? PlayedAtUtc);

public sealed class ApiService
{
    private const string DeviceIdKey = "sicaksoguk_device_id";
    private const string DisplayNameKey = "sicaksoguk_display_name";
    private const string CustomApiUrlKey = "sicaksoguk_api_url";

    private sealed record RecentMatchDto(
        string? RoomCode,
        string? WinnerDisplayName,
        string? WinnerName,
        string? WinnerUserId,
        DateTimeOffset? PlayedAtUtc);

    private readonly HttpClient _httpClient;
    private readonly SessionState _session;

    public string BaseUrl { get; }
    public string? LastAuthError { get; private set; }

    public ApiService(SessionState session)
    {
        _session = session;

        var overrideUrl = Preferences.Default.Get(CustomApiUrlKey, string.Empty);
        if (!string.IsNullOrWhiteSpace(overrideUrl))
        {
            BaseUrl = overrideUrl.TrimEnd('/');
        }
        else
        {
#if DEBUG
            BaseUrl = DeviceInfo.Platform == DevicePlatform.Android
                ? "http://10.0.2.2:5170"
                : "http://127.0.0.1:5170";
#else
            BaseUrl = "https://api.sicaksoguk.app";
#endif
        }

        _httpClient = new HttpClient
        {
            BaseAddress = new Uri(BaseUrl),
            Timeout = TimeSpan.FromSeconds(10)
        };
    }

    public async Task<bool> EnsureAuthenticatedAsync(string? preferredDisplayName = null, CancellationToken ct = default)
    {
        if (_session.IsAuthenticated)
            return true;

        try
        {
            var deviceId = await GetOrCreateDeviceIdAsync();
            var savedName = Preferences.Default.Get(DisplayNameKey, string.Empty);
            var displayName = !string.IsNullOrWhiteSpace(preferredDisplayName)
                ? preferredDisplayName.Trim()
                : (!string.IsNullOrWhiteSpace(savedName) ? savedName : $"Oyuncu{deviceId[..4].ToUpperInvariant()}");

            var request = new GuestLoginRequest(deviceId, displayName, "tr");
            using var response = await _httpClient.PostAsJsonAsync("/api/auth/guest", request, ct);
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(ct);
                LastAuthError = $"Giriş reddedildi ({(int)response.StatusCode}): {errorBody}";
                return false;
            }

            var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(cancellationToken: ct);
            if (auth is null)
            {
                LastAuthError = "Sunucudan boş oturum yanıtı döndü.";
                return false;
            }

            LastAuthError = null;
            _session.ApplyAuth(auth);
            Preferences.Default.Set(DisplayNameKey, auth.DisplayName);
            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
            return true;
        }
        catch (Exception ex)
        {
            LastAuthError = $"Bağlantı hatası ({BaseUrl}): {ex.Message}";
            return false;
        }
    }

    public async Task<WalletDto?> RefreshWalletAsync(CancellationToken ct = default)
    {
        if (!await EnsureAuthenticatedAsync(ct: ct))
            return null;

        var wallet = await _httpClient.GetFromJsonAsync<WalletDto>("/api/wallet/me", ct);
        if (wallet is not null)
            _session.UpdateWallet(wallet);

        return wallet;
    }

    public async Task<WalletDto?> ClaimAdRewardAsync(int ticketsGranted = 2, CancellationToken ct = default)
    {
        if (!await EnsureAuthenticatedAsync(ct: ct))
            return null;

        using var response = await _httpClient.PostAsJsonAsync(
            "/api/wallet/ad-reward",
            new { TicketsGranted = ticketsGranted },
            ct);

        if (!response.IsSuccessStatusCode)
            return null;

        var wallet = await response.Content.ReadFromJsonAsync<WalletDto>(cancellationToken: ct);
        if (wallet is not null)
            _session.UpdateWallet(wallet);

        return wallet;
    }

    public async Task<RoomSnapshotDto?> CreateRoomAsync(RoomSettingsDto settings, CancellationToken ct = default)
    {
        if (!await EnsureAuthenticatedAsync(ct: ct))
            throw new InvalidOperationException(LastAuthError ?? "Sunucuya bağlanılamadı.");

        using var response = await _httpClient.PostAsJsonAsync("/api/rooms", settings, ct);
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(errorBody)
                ? $"Oda oluşturulamadı ({(int)response.StatusCode})."
                : errorBody);
        }

        return await response.Content.ReadFromJsonAsync<RoomSnapshotDto>(cancellationToken: ct);
    }

    public async Task<RoomSnapshotDto?> JoinRoomAsync(string roomCode, CancellationToken ct = default)
    {
        if (!await EnsureAuthenticatedAsync(ct: ct))
            throw new InvalidOperationException(LastAuthError ?? "Sunucuya bağlanılamadı.");

        var normalizedCode = roomCode.Trim().ToUpperInvariant();
        using var response = await _httpClient.PostAsync($"/api/rooms/{normalizedCode}/join", null, ct);
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(errorBody)
                ? "Oda bulunamadı veya dolu."
                : errorBody);
        }

        return await response.Content.ReadFromJsonAsync<RoomSnapshotDto>(cancellationToken: ct);
    }

    public async Task<IReadOnlyList<MapNodeDto>> GetMapAsync(Difficulty difficulty, CancellationToken ct = default)
    {
        if (!await EnsureAuthenticatedAsync(ct: ct))
            return Array.Empty<MapNodeDto>();

        var nodes = await _httpClient.GetFromJsonAsync<List<MapNodeDto>>($"/api/maps/{difficulty}", ct);
        return nodes ?? [];
    }

    public async Task<IReadOnlyList<RecentMatchSummary>> GetRecentMatchesAsync(CancellationToken ct = default)
    {
        if (!await EnsureAuthenticatedAsync(ct: ct))
            return Array.Empty<RecentMatchSummary>();

        var matches = await _httpClient.GetFromJsonAsync<List<RecentMatchDto>>("/api/matches/recent", ct);
        if (matches is null || matches.Count == 0)
            return Array.Empty<RecentMatchSummary>();

        return matches
            .Select(m => new RecentMatchSummary(
                string.IsNullOrWhiteSpace(m.RoomCode) ? "----" : m.RoomCode,
                m.WinnerDisplayName ?? m.WinnerName ?? m.WinnerUserId ?? "Tamamlandı",
                m.PlayedAtUtc))
            .ToList();
    }

    private static async Task<string> GetOrCreateDeviceIdAsync()
    {
        try
        {
            var existing = await SecureStorage.Default.GetAsync(DeviceIdKey);
            if (!string.IsNullOrWhiteSpace(existing))
                return existing;

            var created = Guid.NewGuid().ToString("N");
            await SecureStorage.Default.SetAsync(DeviceIdKey, created);
            return created;
        }
        catch
        {
            var fallback = Preferences.Default.Get(DeviceIdKey, string.Empty);
            if (!string.IsNullOrWhiteSpace(fallback))
                return fallback;

            var created = Guid.NewGuid().ToString("N");
            Preferences.Default.Set(DeviceIdKey, created);
            return created;
        }
    }
}

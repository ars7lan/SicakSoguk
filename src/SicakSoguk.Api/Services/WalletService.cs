using Microsoft.EntityFrameworkCore;
using SicakSoguk.Api.Data;
using SicakSoguk.Api.Data.Entities;
using SicakSoguk.Shared;
using SicakSoguk.Shared.Contracts;

namespace SicakSoguk.Api.Services;

public sealed class WalletService
{
    private readonly AppDbContext _db;

    public WalletService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<WalletDto> GetOrRefreshWalletAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _db.Users
            .Include(u => u.Wallet)
            .FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new InvalidOperationException("Kullanıcı bulunamadı.");

        var wallet = user.Wallet ?? throw new InvalidOperationException("Kullanıcı cüzdanı bulunamadı.");

        bool hasChanges = RefreshIfNewUtcDay(user, wallet);
        if (hasChanges)
        {
            await _db.SaveChangesAsync(ct);
        }

        return new WalletDto(wallet.TicketsRemaining, user.IsVip, wallet.LastResetDateUtc);
    }

    public async Task<bool> TryConsumeTicketAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _db.Users
            .Include(u => u.Wallet)
            .FirstOrDefaultAsync(u => u.Id == userId, ct);

        if (user?.Wallet is null)
            return false;

        RefreshIfNewUtcDay(user, user.Wallet);

        // VIP üye ise bilet düşmeden giriş izni ver
        if (user.IsVip)
        {
            await _db.SaveChangesAsync(ct);
            return true;
        }

        if (user.Wallet.TicketsRemaining <= 0)
        {
            await _db.SaveChangesAsync(ct);
            return false;
        }

        user.Wallet.TicketsRemaining -= 1;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task RefundTicketAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _db.Users
            .Include(u => u.Wallet)
            .FirstOrDefaultAsync(u => u.Id == userId, ct);

        if (user?.Wallet is null || user.IsVip)
            return;

        user.Wallet.TicketsRemaining += 1;
        await _db.SaveChangesAsync(ct);
    }

    public async Task<WalletDto> GrantAdRewardAsync(Guid userId, int ticketsGranted, CancellationToken ct = default)
    {
        var user = await _db.Users
            .Include(u => u.Wallet)
            .FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new InvalidOperationException("Kullanıcı bulunamadı.");

        var wallet = user.Wallet ?? throw new InvalidOperationException("Kullanıcı cüzdanı bulunamadı.");

        RefreshIfNewUtcDay(user, wallet);

        var safeAmount = Math.Clamp(ticketsGranted, 1, 5);
        wallet.TicketsRemaining = Math.Min(wallet.TicketsRemaining + safeAmount, 30);

        await _db.SaveChangesAsync(ct);
        return new WalletDto(wallet.TicketsRemaining, user.IsVip, wallet.LastResetDateUtc);
    }

    private static bool RefreshIfNewUtcDay(UserProfile user, TicketWallet wallet)
    {
        bool changed = false;
        var nowUtc = DateTimeOffset.UtcNow;

        // Süresi dolmuş VIP üyeliği düşür
        if (user.IsVip && user.VipExpiresAtUtc.HasValue && user.VipExpiresAtUtc.Value <= nowUtc)
        {
            user.IsVip = false;
            user.VipExpiresAtUtc = null;
            changed = true;
        }

        // Yeni UTC gününe geçildiyse biletleri 3'e tamamla
        var todayUtc = DateOnly.FromDateTime(nowUtc.UtcDateTime);
        if (wallet.LastResetDateUtc < todayUtc)
        {
            wallet.TicketsRemaining = GameConstants.FreeTicketsPerDay;
            wallet.LastResetDateUtc = todayUtc;
            changed = true;
        }

        return changed;
    }
}

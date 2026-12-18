using Microsoft.EntityFrameworkCore;
using SicakSoguk.Api.Data;
using SicakSoguk.Api.Data.Entities;
using SicakSoguk.Api.Engine;
using SicakSoguk.Api.Services;
using SicakSoguk.Shared;
using SicakSoguk.Shared.Contracts;
using Xunit;

namespace SicakSoguk.Tests;

public sealed class WalletAndConcurrencyTests
{
    private static AppDbContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: $"SicakSogukTest_{Guid.NewGuid():N}")
            .Options;

        return new AppDbContext(options);
    }

    [Fact]
    public async Task WalletService_NewUtcDay_ShouldAutomaticallyResetTicketsToThree()
    {
        await using var db = CreateInMemoryDb();
        var yesterdayUtc = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1));

        var user = new UserProfile
        {
            Id = Guid.NewGuid(),
            DeviceId = "test-device-utc-reset",
            DisplayName = "Fatih",
            Wallet = new TicketWallet
            {
                TicketsRemaining = 0,
                LastResetDateUtc = yesterdayUtc
            }
        };

        db.Users.Add(user);
        await db.SaveChangesAsync();

        var walletService = new WalletService(db);
        var refreshed = await walletService.GetOrRefreshWalletAsync(user.Id);

        Assert.Equal(GameConstants.FreeTicketsPerDay, refreshed.TicketsRemaining);
        Assert.Equal(DateOnly.FromDateTime(DateTime.UtcNow), refreshed.LastResetDateUtc);
    }

    [Fact]
    public async Task WalletService_VipUser_ShouldPlayWithoutConsumingTickets()
    {
        await using var db = CreateInMemoryDb();
        var user = new UserProfile
        {
            Id = Guid.NewGuid(),
            DeviceId = "test-device-vip",
            DisplayName = "VipFatih",
            IsVip = true,
            VipExpiresAtUtc = DateTimeOffset.UtcNow.AddDays(7),
            Wallet = new TicketWallet
            {
                TicketsRemaining = 1,
                LastResetDateUtc = DateOnly.FromDateTime(DateTime.UtcNow)
            }
        };

        db.Users.Add(user);
        await db.SaveChangesAsync();

        var walletService = new WalletService(db);
        bool allowed = await walletService.TryConsumeTicketAsync(user.Id);
        var after = await walletService.GetOrRefreshWalletAsync(user.Id);

        Assert.True(allowed);
        Assert.Equal(1, after.TicketsRemaining);
    }

    [Fact]
    public async Task GameRoomInstance_ConcurrentLockMoves_ShouldNotDoubleFinalize_AndPreserveBluffPrivacy()
    {
        var catalog = new MapCatalogService();
        var lcaEngine = new LcaEngine(catalog);
        var botEngine = new SmartBotEngine(catalog);
        var settings = new RoomSettingsDto(Difficulty.Easy, 15);

        await using var room = new GameRoomInstance("TEST", settings, catalog, lcaEngine, botEngine);

        IReadOnlyDictionary<string, RoundRevealDto>? capturedReveals = null;
        int finalizeCallCount = 0;

        room.OnRoundFinalized = (_, reveals, _, _) =>
        {
            Interlocked.Increment(ref finalizeCallCount);
            capturedReveals = reveals;
            return Task.CompletedTask;
        };

        await room.AddPlayerAsync("user-1", "Fatih");
        await room.AddPlayerAsync("user-2", "Ahmet");
        await room.StartGameAsync("user-1");

        var secretId = (string?)room.GetType()
            .GetField("_secretLeafId", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            ?.GetValue(room);
        Assert.False(string.IsNullOrWhiteSpace(secretId));
        var leaves = catalog.GetAllLeafNodes(Difficulty.Easy)
            .Where(l => l.Id != secretId)
            .ToList();
        string leaf1 = leaves[0].Id;
        string leaf2 = leaves[^1].Id;

        // İki oyuncu tam olarak aynı anda paralel hamle kilitliyor (SemaphoreSlim stres testi)
        var task1 = Task.Run(() => room.LockMoveAsync("user-1", leaf1));
        var task2 = Task.Run(() => room.LockMoveAsync("user-2", leaf2));
        await Task.WhenAll(task1, task2);

        // Tur yalnızca 1 kez kapanmış olmalı
        Assert.Equal(1, finalizeCallCount);
        Assert.NotNull(capturedReveals);

        // Blöf gizliliği kontrolü: Fatih kendi sıcaklığını görmeli ama Ahmet'in sıcaklığını görmemeli!
        var fatihView = capturedReveals!["user-1"];
        var (_, results, _) = fatihView;
        var fatihSelf = results.First(r => r.UserId == "user-1");
        var ahmetSeenByFatih = results.First(r => r.UserId == "user-2");


        Assert.NotNull(fatihSelf.Temperature);
        Assert.Equal(leaf1, fatihSelf.SelectedLeafId);

        Assert.Null(ahmetSeenByFatih.Temperature);
        Assert.Null(ahmetSeenByFatih.SelectedLeafId);
        Assert.False(string.IsNullOrWhiteSpace(ahmetSeenByFatih.TopCategoryId));
    }
}

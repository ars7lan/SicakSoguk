using Microsoft.EntityFrameworkCore;
using SicakSoguk.Api.Data.Entities;

namespace SicakSoguk.Api.Data;

public sealed class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<UserProfile> Users => Set<UserProfile>();
    public DbSet<TicketWallet> TicketWallets => Set<TicketWallet>();
    public DbSet<MatchHistory> MatchHistories => Set<MatchHistory>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<UserProfile>(entity =>
        {
            entity.HasKey(u => u.Id);
            entity.HasIndex(u => u.DeviceId).IsUnique();
            entity.Property(u => u.DeviceId).HasMaxLength(128).IsRequired();
            entity.Property(u => u.DisplayName).HasMaxLength(32).IsRequired();
            entity.Property(u => u.PreferredLocale).HasMaxLength(10).IsRequired();

            entity.HasOne(u => u.Wallet)
                  .WithOne(w => w.User)
                  .HasForeignKey<TicketWallet>(w => w.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TicketWallet>(entity =>
        {
            entity.HasKey(w => w.UserId);
        });

        modelBuilder.Entity<MatchHistory>(entity =>
        {
            entity.HasKey(m => m.Id);
            entity.HasIndex(m => m.PlayedAtUtc);
            entity.Property(m => m.RoomCode).HasMaxLength(8).IsRequired();
            entity.Property(m => m.SecretLeafId).HasMaxLength(128).IsRequired();
        });
    }
}

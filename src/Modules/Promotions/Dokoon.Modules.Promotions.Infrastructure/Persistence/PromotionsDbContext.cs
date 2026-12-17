using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Promotions.Domain.Campaigns;
using Dokoon.Modules.Promotions.Domain.Promos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Dokoon.Modules.Promotions.Infrastructure.Persistence;

public sealed class PromotionsDbContext(DbContextOptions<PromotionsDbContext> options) : ModuleDbContext(options, SchemaName)
{
    public const string SchemaName = "promotions";

    public DbSet<PromoCode> PromoCodes => Set<PromoCode>();
    public DbSet<PromoReservation> PromoReservations => Set<PromoReservation>();
    public DbSet<Campaign> Campaigns => Set<Campaign>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<PromoCode>(b =>
        {
            b.ToTable("promo_codes");
            b.HasIndex(x => x.Code).IsUnique();
        });

        modelBuilder.Entity<PromoReservation>(b =>
        {
            b.ToTable("promo_reservations");
            b.HasIndex(x => x.OrderId).IsUnique();
            b.HasIndex(x => new { x.PromoId, x.Status, x.UserId });
            b.HasOne<PromoCode>().WithMany().HasForeignKey(x => x.PromoId);
        });
        modelBuilder.Entity<Campaign>().ToTable("campaigns");
    }

    public static PromotionsDbContext Create(string connectionString)
        => new(new DbContextOptionsBuilder<PromotionsDbContext>()
            .UseDokoonPostgres(connectionString, SchemaName, typeof(PromotionsDbContext).Assembly)
            .Options);
}

internal sealed class PromotionsDesignTimeFactory : IDesignTimeDbContextFactory<PromotionsDbContext>
{
    public PromotionsDbContext CreateDbContext(string[] args)
        => PromotionsDbContext.Create(Environment.GetEnvironmentVariable("Database__MigrationConnectionString")
            ?? "Host=localhost;Database=dokoon_design_time");
}

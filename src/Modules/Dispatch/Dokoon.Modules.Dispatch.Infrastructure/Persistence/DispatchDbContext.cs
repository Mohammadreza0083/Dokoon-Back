// TDD skeleton (E7)
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Dispatch.Domain.Finance;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.Modules.Dispatch.Domain.Presence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence;

public sealed class DispatchDbContext(DbContextOptions<DispatchDbContext> options) : ModuleDbContext(options, SchemaName)
{
    public const string SchemaName = "dispatch";

    public DbSet<DeliveryJob> DeliveryJobs => Set<DeliveryJob>();
    public DbSet<DeliveryOffer> DeliveryOffers => Set<DeliveryOffer>();
    public DbSet<DeliveryIssue> DeliveryIssues => Set<DeliveryIssue>();
    public DbSet<CourierPresence> CourierPresence => Set<CourierPresence>();

    public DbSet<CourierSettlement> CourierSettlements => Set<CourierSettlement>();
    public DbSet<CourierSettlementDelivery> CourierSettlementDeliveries => Set<CourierSettlementDelivery>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasPostgresExtension("postgis");
    }

    public static DispatchDbContext Create(string connectionString)
        => new(new DbContextOptionsBuilder<DispatchDbContext>()
            .UseDokoonPostgres(connectionString, SchemaName, typeof(DispatchDbContext).Assembly)
            .Options);
}

internal sealed class DispatchDesignTimeFactory : IDesignTimeDbContextFactory<DispatchDbContext>
{
    public DispatchDbContext CreateDbContext(string[] args)
        => DispatchDbContext.Create(Environment.GetEnvironmentVariable("Database__MigrationConnectionString")
            ?? "Host=localhost;Database=dokoon_design_time");
}

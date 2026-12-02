using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Geo.Domain.Cities;
using Dokoon.Modules.Geo.Domain.Zones;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Dokoon.Modules.Geo.Infrastructure.Persistence;

public sealed class GeoDbContext(DbContextOptions<GeoDbContext> options) : ModuleDbContext(options, SchemaName)
{
    public const string SchemaName = "geo";

    public DbSet<City> Cities => Set<City>();
    public DbSet<ServiceZone> Zones => Set<ServiceZone>();

    public static GeoDbContext Create(string connectionString)
        => new(new DbContextOptionsBuilder<GeoDbContext>()
            .UseDokoonPostgres(connectionString, SchemaName, typeof(GeoDbContext).Assembly)
            .Options);
}

/// <summary>Used by the EF tools only (migrations add, bundle).</summary>
internal sealed class GeoDbContextDesignTimeFactory : IDesignTimeDbContextFactory<GeoDbContext>
{
    public GeoDbContext CreateDbContext(string[] args)
        => GeoDbContext.Create(
            Environment.GetEnvironmentVariable("Database__MigrationConnectionString")
            ?? "Host=localhost;Database=dokoon_design_time");
}

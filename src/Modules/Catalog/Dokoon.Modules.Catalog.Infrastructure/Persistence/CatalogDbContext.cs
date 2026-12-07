using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Catalog.Domain.Cuisines;
using Dokoon.Modules.Catalog.Domain.Menu;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence;

public sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options) : ModuleDbContext(options, SchemaName)
{
    public const string SchemaName = "catalog";

    public DbSet<Restaurant> Restaurants => Set<Restaurant>();
    public DbSet<Cuisine> Cuisines => Set<Cuisine>();
    public DbSet<MenuCategory> Categories => Set<MenuCategory>();
    public DbSet<Food> Foods => Set<Food>();

    public static CatalogDbContext Create(string connectionString)
        => new(new DbContextOptionsBuilder<CatalogDbContext>()
            .UseDokoonPostgres(connectionString, SchemaName, typeof(CatalogDbContext).Assembly)
            .Options);
}

internal sealed class CatalogDesignTimeFactory : IDesignTimeDbContextFactory<CatalogDbContext>
{
    public CatalogDbContext CreateDbContext(string[] args)
        => CatalogDbContext.Create(Environment.GetEnvironmentVariable("Database__MigrationConnectionString")
            ?? "Host=localhost;Database=dokoon_design_time");
}

using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Customers.Domain.Addresses;
using Dokoon.Modules.Customers.Domain.Devices;
using Dokoon.Modules.Customers.Domain.Favorites;
using Dokoon.Modules.Customers.Domain.Profiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Dokoon.Modules.Customers.Infrastructure.Persistence;

public sealed class CustomersDbContext(DbContextOptions<CustomersDbContext> options) : ModuleDbContext(options, SchemaName)
{
    public const string SchemaName = "customers";

    public DbSet<CustomerProfile> Profiles => Set<CustomerProfile>();
    public DbSet<CustomerAdminAction> AdminActions => Set<CustomerAdminAction>();
    public DbSet<CustomerSettings> Settings => Set<CustomerSettings>();
    public DbSet<PushDevice> Devices => Set<PushDevice>();
    public DbSet<Address> Addresses => Set<Address>();
    public DbSet<FavoriteRestaurant> Favorites => Set<FavoriteRestaurant>();

    public static CustomersDbContext Create(string connectionString)
        => new(new DbContextOptionsBuilder<CustomersDbContext>()
            .UseDokoonPostgres(connectionString, SchemaName, typeof(CustomersDbContext).Assembly)
            .Options);
}

/// <summary>Used by the EF tools only (migrations add, bundle).</summary>
internal sealed class CustomersDbContextDesignTimeFactory : IDesignTimeDbContextFactory<CustomersDbContext>
{
    public CustomersDbContext CreateDbContext(string[] args)
        => CustomersDbContext.Create(
            Environment.GetEnvironmentVariable("Database__MigrationConnectionString")
            ?? "Host=localhost;Database=dokoon_design_time");
}

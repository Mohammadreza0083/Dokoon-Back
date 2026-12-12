// TDD skeleton (E6)
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Dokoon.Modules.Ordering.Infrastructure.Persistence;

public sealed class OrderingDbContext(DbContextOptions<OrderingDbContext> options) : ModuleDbContext(options, SchemaName)
{
    public const string SchemaName = "ordering";

    public static OrderingDbContext Create(string connectionString)
        => new(new DbContextOptionsBuilder<OrderingDbContext>()
            .UseDokoonPostgres(connectionString, SchemaName, typeof(OrderingDbContext).Assembly)
            .Options);
}

internal sealed class OrderingDesignTimeFactory : IDesignTimeDbContextFactory<OrderingDbContext>
{
    public OrderingDbContext CreateDbContext(string[] args)
        => OrderingDbContext.Create(Environment.GetEnvironmentVariable("Database__MigrationConnectionString")
            ?? "Host=localhost;Database=dokoon_design_time");
}

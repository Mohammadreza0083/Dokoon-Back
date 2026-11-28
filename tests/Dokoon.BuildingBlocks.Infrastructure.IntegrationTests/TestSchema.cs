using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;

public sealed class TestOrderConfiguration : IEntityTypeConfiguration<TestOrder>
{
    public void Configure(EntityTypeBuilder<TestOrder> builder) => builder.ToTable("test_orders");
}

public static class TestSchema
{
    /// <summary>
    /// Creates the test module's tables once. EnsureCreated cannot be used: the container is shared and
    /// EnsureCreated does nothing as soon as the database has any table.
    /// </summary>
    public static async Task EnsureAsync(string ownerConnectionString, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(ownerConnectionString);
        await connection.OpenAsync(ct);
        await using var exists = new NpgsqlCommand("SELECT to_regclass('testmod.test_orders') IS NOT NULL", connection);
        if ((bool)(await exists.ExecuteScalarAsync(ct))!)
        {
            return;
        }

        await using var context = TestDbContext.Create(ownerConnectionString);
        await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync(ct);
    }
}

using System.Reflection;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.BuildingBlocks.Infrastructure.Persistence;

public static class DbContextOptionsExtensions
{
    public const string HistoryTable = "__ef_migrations_history";

    public static DbContextOptionsBuilder UseDokoonPostgres(
        this DbContextOptionsBuilder builder, string connectionString, string schema, Assembly migrationsAssembly)
    {
        ArgumentNullException.ThrowIfNull(migrationsAssembly);
        return builder
            .UseNpgsql(connectionString, npgsql =>
            {
                npgsql.UseNetTopologySuite();
                npgsql.MigrationsAssembly(migrationsAssembly.GetName().Name);
                npgsql.MigrationsHistoryTable(HistoryTable, schema);
            })
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(OutboxInterceptor.Instance);
    }

    public static DbContextOptionsBuilder<TContext> UseDokoonPostgres<TContext>(
        this DbContextOptionsBuilder<TContext> builder, string connectionString, string schema, Assembly migrationsAssembly)
        where TContext : DbContext
    {
        UseDokoonPostgres((DbContextOptionsBuilder)builder, connectionString, schema, migrationsAssembly);
        return builder;
    }
}

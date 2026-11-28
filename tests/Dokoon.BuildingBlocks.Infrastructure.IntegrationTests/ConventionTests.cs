using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using NetTopologySuite.Geometries;
using Npgsql;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure.Internal;

namespace Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class ConventionTests(PostgresFixture db) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await TestSchema.EnsureAsync(db.Owner, Ct); // test-only; production uses migration bundles
    }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Names_are_snake_case_in_module_schema_with_timestamptz_and_geometry()
    {
        await using var c = new NpgsqlConnection(db.Owner);
        await c.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT column_name, data_type, udt_name FROM information_schema.columns WHERE table_schema='testmod' AND table_name='test_orders'", c);
        var cols = new Dictionary<string, (string Type, string Udt)>();
        await using (var r = await cmd.ExecuteReaderAsync(Ct))
            while (await r.ReadAsync(Ct)) cols[r.GetString(0)] = (r.GetString(1), r.GetString(2));

        cols.Keys.ShouldBe(["id", "customer_name", "placed_at", "location"], ignoreOrder: true);
        cols["placed_at"].Type.ShouldBe("timestamp with time zone");
        cols["location"].Udt.ShouldBe("geometry");
        cols["id"].Udt.ShouldBe("uuid");
    }

    [Fact]
    public void Migrations_history_lives_in_module_schema()
    {
        using var ctx = TestDbContext.Create(db.App);
        var ext = ctx.GetService<IDbContextOptions>().FindExtension<NpgsqlOptionsExtension>()!;
        ext.MigrationsHistoryTableSchema.ShouldBe("testmod");
        ext.MigrationsHistoryTableName.ShouldBe("__ef_migrations_history");
    }

    [Fact]
    public async Task DateTimeOffset_is_stored_and_read_as_utc()
    {
        var id = Ids.New();
        await using (var ctx = TestDbContext.Create(db.App))
        {
            ctx.Orders.Add(new TestOrder(id, "x", new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.FromHours(3.5)), new Point(51.4, 35.7) { SRID = 4326 }));
            await ctx.SaveChangesAsync(Ct);
        }
        await using var read = TestDbContext.Create(db.App);
        var o = await read.Orders.SingleAsync(x => x.Id == id, Ct);
        o.PlacedAt.Offset.ShouldBe(TimeSpan.Zero);
        o.PlacedAt.UtcDateTime.ShouldBe(new DateTime(2026, 11, 28, 6, 30, 0, DateTimeKind.Utc));
    }

    [Fact]
    public void DateTime_properties_are_forbidden()
    {
        using var ctx = new BadDbContext(new DbContextOptionsBuilder<BadDbContext>()
            .UseDokoonPostgres(db.App, "bad", typeof(BadDbContext).Assembly).Options);
        var ex = Should.Throw<InvalidOperationException>(() => _ = ctx.Model);
        ex.Message.ShouldContain("BadEntity.CreatedAt");
        ex.Message.ShouldContain("DateTime");
    }
}

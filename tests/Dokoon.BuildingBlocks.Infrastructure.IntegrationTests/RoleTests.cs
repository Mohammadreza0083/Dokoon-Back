using Npgsql;

namespace Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class RoleTests(PostgresFixture db)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task Exec(string cs, string sql)
    {
        await using var c = new NpgsqlConnection(cs);
        await c.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand(sql, c);
        await cmd.ExecuteNonQueryAsync(Ct);
    }

    [Fact]
    public async Task App_role_has_dml_but_no_ddl()
    {
        await Exec(db.Owner, "CREATE SCHEMA IF NOT EXISTS roletest; CREATE TABLE IF NOT EXISTS roletest.t (id int primary key);");

        await Exec(db.App, "INSERT INTO roletest.t VALUES (1); UPDATE roletest.t SET id = 2; SELECT * FROM roletest.t; DELETE FROM roletest.t;");

        (await Should.ThrowAsync<PostgresException>(() => Exec(db.App, "CREATE TABLE roletest.x (id int)"))).SqlState.ShouldBe("42501");
        (await Should.ThrowAsync<PostgresException>(() => Exec(db.App, "TRUNCATE roletest.t"))).SqlState.ShouldBe("42501");
        (await Should.ThrowAsync<PostgresException>(() => Exec(db.App, "DROP TABLE roletest.t"))).SqlState.ShouldBe("42501");
        (await Should.ThrowAsync<PostgresException>(() => Exec(db.App, "CREATE SCHEMA evil"))).SqlState.ShouldBe("42501");
        (await Should.ThrowAsync<PostgresException>(() => Exec(db.App, "CREATE TABLE public.x (id int)"))).SqlState.ShouldBe("42501");
    }

    [Fact]
    public async Task Postgis_is_available() => await Exec(db.App, "SELECT PostGIS_Version()");
}

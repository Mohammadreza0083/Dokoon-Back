using Npgsql;
using Testcontainers.PostgreSql;

namespace Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;

public sealed class PostgresFixture : IAsyncLifetime
{
    public const string OwnerPassword = "test_owner_pw";
    public const string AppPassword = "test_app_pw";
    private readonly PostgreSqlContainer _pg = new PostgreSqlBuilder("postgis/postgis:17-3.5").WithDatabase("dokoon").Build();

    public string Owner => Conn("dokoon_owner", OwnerPassword);
    public string App => Conn("dokoon_app", AppPassword);

    public async ValueTask InitializeAsync()
    {
        await _pg.StartAsync();
        var sql = await File.ReadAllBytesAsync(Path.Combine(RepoRoot(), "deploy/db/init/sql/roles.sql"));
        await _pg.CopyAsync(sql, "/tmp/roles.sql");
        var r = await _pg.ExecAsync(["psql", "-v", "ON_ERROR_STOP=1", "-U", "postgres", "-d", "dokoon",
            "-v", $"owner_password={OwnerPassword}", "-v", $"app_password={AppPassword}", "-v", "dbname=dokoon", "-f", "/tmp/roles.sql"]);
        if (r.ExitCode != 0) throw new InvalidOperationException(r.Stderr);
    }

    public ValueTask DisposeAsync() => _pg.DisposeAsync();

    private string Conn(string user, string pw) => new NpgsqlConnectionStringBuilder(_pg.GetConnectionString()) { Username = user, Password = pw }.ConnectionString;

    public static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "Dokoon.slnx"))) d = d.Parent;
        return d?.FullName ?? throw new DirectoryNotFoundException("Dokoon.slnx not found");
    }
}

[CollectionDefinition(nameof(PostgresCollection))]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>;

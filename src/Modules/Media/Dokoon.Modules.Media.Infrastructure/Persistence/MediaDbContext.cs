using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Media.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Dokoon.Modules.Media.Infrastructure.Persistence;

public sealed class MediaDbContext(DbContextOptions<MediaDbContext> options) : ModuleDbContext(options, SchemaName)
{
    public const string SchemaName = "media";

    public DbSet<Upload> Uploads => Set<Upload>();

    public static MediaDbContext Create(string connectionString)
        => new(new DbContextOptionsBuilder<MediaDbContext>()
            .UseDokoonPostgres(connectionString, SchemaName, typeof(MediaDbContext).Assembly)
            .Options);
}

/// <summary>Used by the EF tools only (migrations add, bundle).</summary>
internal sealed class MediaDbContextDesignTimeFactory : IDesignTimeDbContextFactory<MediaDbContext>
{
    public MediaDbContext CreateDbContext(string[] args)
        => MediaDbContext.Create(
            Environment.GetEnvironmentVariable("Database__MigrationConnectionString")
            ?? "Host=localhost;Database=dokoon_design_time");
}

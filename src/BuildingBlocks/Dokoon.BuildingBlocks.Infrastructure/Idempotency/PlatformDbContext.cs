using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.BuildingBlocks.Infrastructure.Persistence.Conventions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Dokoon.BuildingBlocks.Infrastructure.Idempotency;

public sealed class IdempotencyRecord
{
    public required string Scope { get; init; }
    public required string Key { get; init; }
    public required string RequestHash { get; init; }
    public int? StatusCode { get; set; }
    public string? ResponseBody { get; set; }

    /// <summary>The Location header of a created response, replayed with it.</summary>
    public string? Location { get; set; }

    /// <summary>Until when the current owner may finish; an expired lease can be taken over.</summary>
    public DateTimeOffset? LockedUntil { get; set; }

    public DateTimeOffset ExpiresAt { get; init; }
}

/// <summary>Cross-module infrastructure tables.</summary>
public sealed class PlatformDbContext(DbContextOptions<PlatformDbContext> options) : DbContext(options)
{
    public const string Schema = "platform";

    public DbSet<IdempotencyRecord> IdempotencyKeys => Set<IdempotencyRecord>();

    public static PlatformDbContext Create(string connectionString)
        => new(new DbContextOptionsBuilder<PlatformDbContext>()
            .UseDokoonPostgres(connectionString, Schema, typeof(PlatformDbContext).Assembly)
            .Options);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.AddDokoonConventions();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<IdempotencyRecord>(builder =>
        {
            builder.ToTable("idempotency_keys");
            builder.HasKey(x => new { x.Scope, x.Key });
            builder.Property(x => x.Scope).HasMaxLength(IdempotencyStore.MaxKeyLength);
            builder.Property(x => x.Key).HasMaxLength(IdempotencyStore.MaxKeyLength);
            builder.Property(x => x.RequestHash).HasMaxLength(IdempotencyStore.MaxKeyLength);
            builder.Property(x => x.Location).HasMaxLength(IdempotencyStore.MaxLocationLength);
            builder.HasIndex(x => x.ExpiresAt);
        });
    }
}

/// <summary>Used by the EF tools only (migrations add, bundle).</summary>
internal sealed class PlatformDbContextDesignTimeFactory : IDesignTimeDbContextFactory<PlatformDbContext>
{
    public PlatformDbContext CreateDbContext(string[] args)
        => PlatformDbContext.Create(
            Environment.GetEnvironmentVariable("Database__MigrationConnectionString")
            ?? "Host=localhost;Database=dokoon_design_time");
}

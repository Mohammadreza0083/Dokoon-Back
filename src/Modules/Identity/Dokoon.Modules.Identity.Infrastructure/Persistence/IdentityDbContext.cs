using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Domain.Otp;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Dokoon.Modules.Identity.Infrastructure.Persistence;

public sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options) : ModuleDbContext(options, SchemaName)
{
    public const string SchemaName = "identity";

    public DbSet<OtpChallenge> OtpChallenges => Set<OtpChallenge>();

    public static IdentityDbContext Create(string connectionString)
        => new(new DbContextOptionsBuilder<IdentityDbContext>()
            .UseDokoonPostgres(connectionString, SchemaName, typeof(IdentityDbContext).Assembly)
            .Options);
}

/// <summary>Used by the EF tools only (migrations add, bundle).</summary>
internal sealed class IdentityDbContextDesignTimeFactory : IDesignTimeDbContextFactory<IdentityDbContext>
{
    public IdentityDbContext CreateDbContext(string[] args)
        => IdentityDbContext.Create(
            Environment.GetEnvironmentVariable("Database__MigrationConnectionString")
            ?? "Host=localhost;Database=dokoon_design_time");
}

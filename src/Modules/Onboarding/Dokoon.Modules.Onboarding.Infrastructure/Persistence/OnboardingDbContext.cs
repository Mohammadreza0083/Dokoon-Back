using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Dokoon.Modules.Onboarding.Infrastructure.Persistence;

public sealed class OnboardingDbContext(DbContextOptions<OnboardingDbContext> options) : ModuleDbContext(options, SchemaName)
{
    public const string SchemaName = "onboarding";

    public static OnboardingDbContext Create(string connectionString)
        => new(new DbContextOptionsBuilder<OnboardingDbContext>()
            .UseDokoonPostgres(connectionString, SchemaName, typeof(OnboardingDbContext).Assembly)
            .Options);
}

internal sealed class OnboardingDesignTimeFactory : IDesignTimeDbContextFactory<OnboardingDbContext>
{
    public OnboardingDbContext CreateDbContext(string[] args)
        => OnboardingDbContext.Create(Environment.GetEnvironmentVariable("Database__MigrationConnectionString")
            ?? "Host=localhost;Database=dokoon_design_time");
}

using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Onboarding.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Dokoon.Modules.Onboarding.Infrastructure.Persistence;

public sealed class OnboardingDbContext(DbContextOptions<OnboardingDbContext> options) : ModuleDbContext(options, SchemaName)
{
    public const string SchemaName = "onboarding";

    public DbSet<RestaurantApplication> RestaurantApplications => Set<RestaurantApplication>();
    public DbSet<PartnerDocument> PartnerDocuments => Set<PartnerDocument>();
    public DbSet<Domain.Courier> Couriers => Set<Domain.Courier>();
    public DbSet<Fleet> Fleets => Set<Fleet>();
    public DbSet<ShebaChangeRequest> ShebaChangeRequests => Set<ShebaChangeRequest>();

    public DbSet<PayoutAccount> PayoutAccounts => Set<PayoutAccount>();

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

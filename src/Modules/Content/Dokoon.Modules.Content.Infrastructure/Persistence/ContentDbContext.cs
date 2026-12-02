using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Content.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Dokoon.Modules.Content.Infrastructure.Persistence;

public sealed class ContentDbContext(DbContextOptions<ContentDbContext> options) : ModuleDbContext(options, SchemaName)
{
    public const string SchemaName = "content";

    public DbSet<AppConfig> AppConfigs => Set<AppConfig>();
    public DbSet<ContentPage> Pages => Set<ContentPage>();
    public DbSet<DocType> DocTypes => Set<DocType>();
    public DbSet<RejectReason> RejectReasons => Set<RejectReason>();
    public DbSet<Faq> Faqs => Set<Faq>();
    public DbSet<SupportContact> Contacts => Set<SupportContact>();
    public DbSet<SocialLink> Socials => Set<SocialLink>();

    public static ContentDbContext Create(string connectionString)
        => new(new DbContextOptionsBuilder<ContentDbContext>()
            .UseDokoonPostgres(connectionString, SchemaName, typeof(ContentDbContext).Assembly)
            .Options);
}

/// <summary>Used by the EF tools only (migrations add, bundle).</summary>
internal sealed class ContentDbContextDesignTimeFactory : IDesignTimeDbContextFactory<ContentDbContext>
{
    public ContentDbContext CreateDbContext(string[] args)
        => ContentDbContext.Create(
            Environment.GetEnvironmentVariable("Database__MigrationConnectionString")
            ?? "Host=localhost;Database=dokoon_design_time");
}

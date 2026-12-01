using System.Text.RegularExpressions;
using Dokoon.BuildingBlocks.Infrastructure.Inbox;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.BuildingBlocks.Infrastructure.Persistence.Conventions;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.BuildingBlocks.Infrastructure.Persistence;

/// <summary>Base context of every module: own schema, outbox, inbox and UTC-only time.</summary>
public abstract partial class ModuleDbContext : DbContext
{
    protected ModuleDbContext(DbContextOptions options, string schema) : base(options)
    {
        // The schema name is concatenated into raw SQL (outbox, inbox), so it must be a plain identifier.
        Schema = SchemaName().IsMatch(schema)
            ? schema
            : throw new ArgumentException($"'{schema}' is not a valid schema name.", nameof(schema));
    }

    public string Schema { get; }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.AddDokoonConventions();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Ignore<IDomainEvent>();
        modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());
        modelBuilder.ApplyConfiguration(new InboxMessageConfiguration());
        modelBuilder.ApplyConfigurationsFromAssembly(GetType().Assembly);
    }

    [GeneratedRegex(@"^[a-z][a-z0-9_]{0,62}\z")]
    private static partial Regex SchemaName();
}

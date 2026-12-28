// TDD skeleton (E8)
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Domain.Refunds;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Dokoon.Modules.Payments.Infrastructure.Persistence;

public sealed class PaymentsDbContext(DbContextOptions<PaymentsDbContext> options) : ModuleDbContext(options, SchemaName)
{
    public const string SchemaName = "payments";

    public DbSet<PaymentGatewaySetting> GatewaySettings => Set<PaymentGatewaySetting>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Refund> Refunds => Set<Refund>();
    public DbSet<AdminPaymentAction> AdminPaymentActions => Set<AdminPaymentAction>();
    public DbSet<ReconciliationRun> ReconciliationRuns => Set<ReconciliationRun>();

    public static PaymentsDbContext Create(string connectionString)
        => new(new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseDokoonPostgres(connectionString, SchemaName, typeof(PaymentsDbContext).Assembly)
            .Options);
}

internal sealed class PaymentsDesignTimeFactory : IDesignTimeDbContextFactory<PaymentsDbContext>
{
    public PaymentsDbContext CreateDbContext(string[] args)
        => PaymentsDbContext.Create(Environment.GetEnvironmentVariable("Database__MigrationConnectionString")
            ?? "Host=localhost;Database=dokoon_design_time");
}

public sealed class ReconciliationRun
{
    public Guid Id { get; private set; }
    public DateOnly Day { get; private set; }
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public int Checked { get; private set; }
    public int Recovered { get; private set; }
    public int RefundsCreated { get; private set; }
    public int Mismatches { get; private set; }
}

using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Finance.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Dokoon.Modules.Finance.Infrastructure;

public sealed class FinanceDbContext(DbContextOptions<FinanceDbContext> options) : DbContext(options)
{
    public const string Schema = "finance";

    public DbSet<FrozenRestaurantStatement> Statements => Set<FrozenRestaurantStatement>();
    public DbSet<StatementOrder> StatementOrders => Set<StatementOrder>();
    public DbSet<DebtPayment> DebtPayments => Set<DebtPayment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        var statements = modelBuilder.Entity<FrozenRestaurantStatement>();
        statements.ToTable("restaurant_statements");
        statements.HasKey(statement => statement.Id);
        statements.Property(statement => statement.Id).ValueGeneratedNever();
        statements.Property(statement => statement.Name).HasMaxLength(80);
        statements.Property(statement => statement.CommissionRate).HasPrecision(5, 2);
        statements.Property(statement => statement.FreezeReason).HasMaxLength(500);
        statements.Property(statement => statement.PayoutReason).HasMaxLength(500);
        statements.Property(statement => statement.FirstApprovalReason).HasMaxLength(500);
        statements.HasIndex(statement => new { statement.RestaurantId, statement.CityId, statement.FrozenAt });
        statements.HasIndex(statement => new { statement.CityId, statement.FrozenAt });
        var orders = modelBuilder.Entity<StatementOrder>();
        orders.ToTable("statement_orders");
        orders.HasKey(order => order.OrderId);
        orders.Property(order => order.OrderId).ValueGeneratedNever();
        orders.HasOne<FrozenRestaurantStatement>().WithMany().HasForeignKey(order => order.StatementId)
            .OnDelete(DeleteBehavior.Restrict);
        var payments = modelBuilder.Entity<DebtPayment>();
        payments.ToTable("debt_payments", table => table.HasCheckConstraint("ck_debt_payments_amount", "amount > 0"));
        payments.HasKey(payment => payment.Id);
        payments.Property(payment => payment.Id).ValueGeneratedNever();
        payments.HasIndex(payment => new { payment.PaymentId, payment.CityId }).IsUnique();
        payments.HasIndex(payment => payment.RestaurantId);
        payments.HasIndex(payment => payment.StatementId);
        payments.HasOne<FrozenRestaurantStatement>().WithMany().HasForeignKey(payment => payment.StatementId)
            .OnDelete(DeleteBehavior.Restrict);
        FinanceSettingsStore.Configure(modelBuilder.Entity<FinanceSettingsRevision>());
    }

    public static FinanceDbContext Create(string connectionString)
        => new(new DbContextOptionsBuilder<FinanceDbContext>()
            .UseDokoonPostgres(connectionString, Schema, typeof(FinanceDbContext).Assembly).Options);
}

public sealed record StatementOrder(Guid OrderId, Guid StatementId);

internal sealed class FinanceDesignTimeFactory : IDesignTimeDbContextFactory<FinanceDbContext>
{
    public FinanceDbContext CreateDbContext(string[] args)
        => FinanceDbContext.Create(Environment.GetEnvironmentVariable("Database__MigrationConnectionString")
            ?? "Host=localhost;Database=dokoon_design_time");
}

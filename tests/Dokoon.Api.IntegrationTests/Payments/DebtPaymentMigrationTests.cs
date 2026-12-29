using Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dokoon.Api.IntegrationTests.Payments;

public sealed class DebtPaymentMigrationTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Migration_preserves_existing_order_payment_and_rejects_invalid_subject()
    {
        var ct = TestContext.Current.CancellationToken;
        var id = Ids.New();
        var order = Ids.New();
        var customer = Ids.New();
        var now = TimeProvider.System.GetUtcNow();
        await using var db = PaymentsDbContext.Create(postgres.Owner);
        await db.Database.GetService<IMigrator>().MigrateAsync("20261229050000_Payments_LoghmechiNames", ct);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO payments.payments
                (id, order_id, customer_user_id, amount_toman, kind, status, created_at, expires_at)
            VALUES ({id}, {order}, {customer}, {100_000L}, 'zibal', 'Initiated', {now}, {now.AddMinutes(15)})
            """, ct);

        await db.Database.MigrateAsync(ct);
        var migrated = await db.Payments.AsNoTracking().SingleAsync(row => row.Id == id, ct);
        migrated.Purpose.ShouldBe("order");
        migrated.OrderId.ShouldBe(order);
        migrated.RestaurantId.ShouldBeNull();
        migrated.AmountToman.ShouldBe(100_000L);
        migrated.Status.ShouldBe(PaymentStatus.Initiated);
        var ex = await Should.ThrowAsync<Npgsql.PostgresException>(() =>
            db.Database.ExecuteSqlAsync($"UPDATE payments.payments SET order_id = NULL WHERE id = {id}", ct));
        ex.SqlState.ShouldBe(Npgsql.PostgresErrorCodes.CheckViolation);
    }
}

using Dokoon.Modules.Payments.Application.Payments;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Payments.Infrastructure;

/// <summary>Payments schema access for the initiator, the callback and the attempt expirer.</summary>
public sealed class PaymentStore(PaymentsDbContext db) : IPaymentStore, IPaymentSettlementStore
{
    public Task<Payment?> FindAsync(string kind, string providerRef, CancellationToken ct)
        => db.Payments.AsNoTracking()
            .SingleOrDefaultAsync(payment => payment.Kind == kind && payment.ProviderRef == providerRef, ct);

    public Task<PaymentStatus?> StatusAsync(Guid paymentId, CancellationToken ct)
        => db.Payments.AsNoTracking()
            .Where(payment => payment.Id == paymentId)
            .Select(payment => (PaymentStatus?)payment.Status)
            .SingleOrDefaultAsync(ct);

    public Task<string?> FailureReasonAsync(Guid paymentId, CancellationToken ct)
        => db.Payments.AsNoTracking().Where(payment => payment.Id == paymentId)
            .Select(payment => payment.FailureReason).SingleOrDefaultAsync(ct);

    public Task<int> CountDebtAttemptsAsync(Guid restaurantId, DateTimeOffset since, CancellationToken ct)
        => db.Payments.CountAsync(payment => payment.RestaurantId == restaurantId && payment.CreatedAt >= since, ct);

    public Task<int> CountAttemptsAsync(Guid orderId, CancellationToken ct)
        => db.Payments.CountAsync(payment => payment.OrderId == orderId, ct);

    public void Add(Payment payment) => db.Payments.Add(payment);

    public Task<T> ExecuteForOrderAsync<T>(Guid orderId, Func<CancellationToken, Task<T>> body, CancellationToken ct)
        => ExecuteForSubjectAsync($"payments-start:{orderId}", body, ct);

    public Task<T> ExecuteForRestaurantAsync<T>(Guid restaurantId, Func<CancellationToken, Task<T>> body, CancellationToken ct)
        => ExecuteForSubjectAsync($"payments-debt-start:{restaurantId}", body, ct);

    private async Task<T> ExecuteForSubjectAsync<T>(string key, Func<CancellationToken, Task<T>> body, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
        var result = await body(ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task ExecuteLockedAsync(Guid paymentId, Func<Payment?, CancellationToken, Task> body,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(body);
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(ct)
            : null;

        // PostgreSQL re-reads the row after obtaining the lock under READ COMMITTED.
        var payment = (await db.Payments
                .FromSql($"SELECT * FROM payments.payments WHERE id = {paymentId} FOR UPDATE")
                .ToListAsync(ct))
            .SingleOrDefault();
        await body(payment, ct);
        if (transaction is not null)
        {
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
    }
}

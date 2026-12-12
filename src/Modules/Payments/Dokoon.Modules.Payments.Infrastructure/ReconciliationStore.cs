using Dokoon.Modules.Payments.Application.Refunds;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Domain.Refunds;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Payments.Infrastructure;

public sealed partial class ReconciliationStore(PaymentsDbContext db, RefundStore refunds, TimeProvider clock,
    ILogger<ReconciliationStore> logger) : IReconciliationStore
{
    public async Task<ReconciliationReport> RunOnceAsync(DateOnly day,
        Func<CancellationToken, Task<ReconciliationReport>> reconcile, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // A failed run rolls back the claim along with its local payment and refund changes.
        var claimed = await db.Database.ExecuteSqlAsync($"""
            INSERT INTO payments.reconciliation_runs (id, day, started_at, "checked", recovered, refunds_created, mismatches)
            VALUES ({Ids.New()}, {day}, {clock.GetUtcNow()}, 0, 0, 0, 0)
            ON CONFLICT (day) DO NOTHING
            """, ct);
        if (claimed == 0)
        {
            return await db.ReconciliationRuns.Where(run => run.Day == day)
                .Select(run => new ReconciliationReport(run.Day, run.Checked, run.Recovered, run.RefundsCreated, run.Mismatches))
                .SingleAsync(ct);
        }

        var report = await reconcile(ct);
        await db.ReconciliationRuns.Where(run => run.Day == day).ExecuteUpdateAsync(setters => setters
            .SetProperty(run => run.CompletedAt, clock.GetUtcNow())
            .SetProperty(run => run.Checked, report.Checked)
            .SetProperty(run => run.Recovered, report.Recovered)
            .SetProperty(run => run.RefundsCreated, report.RefundsCreated)
            .SetProperty(run => run.Mismatches, report.Mismatches), ct);
        await transaction.CommitAsync(ct);

        LogReport(logger, day, report.Checked, report.Recovered, report.RefundsCreated, report.Mismatches);
        return report;
    }

    public async Task<IReadOnlyList<Payment>> ListAsync(DateOnly day, CancellationToken ct)
    {
        var start = PaymentReconciler.TehranUtc(day, TimeOnly.MinValue);
        var end = PaymentReconciler.TehranUtc(day.AddDays(1), TimeOnly.MinValue);
        var expiredBefore = clock.GetUtcNow() - PaymentAttemptExpirer.Grace;

        return await db.Payments.AsNoTracking().Where(payment => payment.CreatedAt >= start && payment.CreatedAt < end
                && (payment.Status == PaymentStatus.Succeeded
                    || (payment.Status == PaymentStatus.Initiated && payment.ExpiresAt < expiredBefore)))
            .OrderBy(payment => payment.Id).ToListAsync(ct);
    }

    public async Task<bool> IsSucceededAsync(Guid paymentId, CancellationToken ct)
    {
        // Settlement participates in the day transaction. Flush its payment and outbox before reading the outcome.
        await db.SaveChangesAsync(ct);
        return await db.Payments.AnyAsync(payment => payment.Id == paymentId && payment.Status == PaymentStatus.Succeeded, ct);
    }

    public Task<bool> TryAddRefundAsync(Refund refund, CancellationToken ct) => refunds.TryAddAsync(refund, ct);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Payment reconciliation for {Day} checked {Checked}, recovered {Recovered}, created {RefundsCreated} refunds, and found {Mismatches} mismatches")]
    private static partial void LogReport(ILogger logger, DateOnly day, int @checked, int recovered, int refundsCreated, int mismatches);
}

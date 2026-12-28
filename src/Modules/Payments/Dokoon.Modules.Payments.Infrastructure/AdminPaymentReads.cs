using Dokoon.Modules.Payments.Application.Payments;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Domain.Refunds;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Payments.Infrastructure;

public sealed class AdminPaymentReads(PaymentsDbContext db) : IAdminPaymentReads
{
    public async Task<IReadOnlyList<AdminPaymentCandidate>> ListAsync(AdminPaymentPosition? before, int take,
        CancellationToken ct)
    {
        var payments = db.Payments.AsNoTracking();
        if (before is { } cursor)
        {
            payments = payments.Where(payment => payment.CreatedAt < cursor.CreatedAt ||
                (payment.CreatedAt == cursor.CreatedAt && payment.Id.CompareTo(cursor.Id) < 0));
        }

        return await Project(payments.OrderByDescending(payment => payment.CreatedAt).ThenByDescending(payment => payment.Id)
            .Take(take)).ToArrayAsync(ct);
    }

    public Task<AdminPaymentCandidate?> FindAsync(Guid id, CancellationToken ct)
        => Project(db.Payments.AsNoTracking().Where(payment => payment.Id == id)).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<Refund>> RefundsAsync(Guid id, CancellationToken ct)
        => await db.Refunds.AsNoTracking().Where(refund => refund.PaymentId == id && refund.Status != RefundStatus.Failed)
            .OrderBy(refund => refund.CreatedAt).ThenBy(refund => refund.Id).ToArrayAsync(ct);

    public async Task<IReadOnlyDictionary<Guid, string>> PayersAsync(Guid id, CancellationToken ct)
        => await db.AdminPaymentActions.AsNoTracking()
            .Where(action => action.PaymentId == id && action.RefundId != null && action.Payer != null)
            .ToDictionaryAsync(action => action.RefundId!.Value, action => action.Payer!, ct);

    private IQueryable<AdminPaymentCandidate> Project(IQueryable<Payment> payments)
        => payments.Select(payment => new AdminPaymentCandidate(payment,
            db.Refunds.Where(refund => refund.PaymentId == payment.Id && refund.Status == RefundStatus.Succeeded)
                .Sum(refund => refund.AmountToman),
            db.Refunds.Where(refund => refund.PaymentId == payment.Id &&
                    (refund.Status == RefundStatus.Pending || refund.Status == RefundStatus.ManualRequired))
                .Sum(refund => refund.AmountToman)));
}

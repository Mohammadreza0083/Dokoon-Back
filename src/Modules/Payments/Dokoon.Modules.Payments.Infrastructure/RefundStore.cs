using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Payments.Application.Refunds;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Domain.Refunds;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Payments.Infrastructure;

public sealed class RefundStore(PaymentsDbContext db) : IAdminRefundStore, IRefundCoverage
{
    public async Task<IReadOnlyList<Refund>> ListAsync(RefundStatus? status, CursorPosition? cursor, int take,
        CancellationToken ct)
    {
        var query = db.Refunds.AsNoTracking();
        if (status is { } filter)
        {
            query = query.Where(refund => refund.Status == filter);
        }

        if (cursor is { } position)
        {
            query = query.Where(refund => refund.CreatedAt < position.SortKey
                || (refund.CreatedAt == position.SortKey && refund.Id.CompareTo(position.Id) < 0));
        }

        return await query.OrderByDescending(refund => refund.CreatedAt).ThenByDescending(refund => refund.Id)
            .Take(take).ToListAsync(ct);
    }

    public async Task<Refund?> LockAsync(Guid id, CancellationToken ct)
        => (await db.Refunds.FromSql($"SELECT * FROM payments.refunds WHERE id = {id} FOR UPDATE").ToListAsync(ct))
            .SingleOrDefault();

    public Task<bool> IsFullyRefundedAsync(Guid paymentId, Guid orderId, CancellationToken ct)
        => db.Payments.AnyAsync(payment => payment.Id == paymentId && payment.OrderId == orderId
            && db.Refunds.Where(row => row.PaymentId == payment.Id && row.Status == RefundStatus.Succeeded)
                .Sum(row => row.AmountToman) == payment.AmountToman, ct);

    public async Task<bool> TryAddAsync(Refund refund, CancellationToken ct)
    {
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(ct) : null;
        var payment = (await db.Payments.FromSql($"SELECT * FROM payments.payments WHERE id = {refund.PaymentId} FOR UPDATE")
            .AsNoTracking().ToListAsync(ct)).SingleOrDefault();
        if (payment is null || payment.OrderId != refund.OrderId || payment.Status != PaymentStatus.Succeeded)
        {
            return false;
        }

        var reserved = await db.Refunds.Where(row => row.PaymentId == payment.Id).SumAsync(row => row.AmountToman, ct);
        var amount = Refund.ReservableAmount(payment.AmountToman, reserved, refund.AmountToman, refund.Reason == Refund.PickupReason);
        if (amount == 0)
        {
            return false;
        }

        var inserted = await db.Database.ExecuteSqlAsync($"""
            INSERT INTO payments.refunds (id, payment_id, order_id, amount_toman, reason, status, created_at, updated_at)
            VALUES ({refund.Id}, {refund.PaymentId}, {refund.OrderId}, {amount}, {refund.Reason},
                {refund.Status.ToString()}, {refund.CreatedAt}, {refund.UpdatedAt})
            ON CONFLICT (payment_id, reason) DO NOTHING
            """, ct) == 1;
        if (transaction is not null)
        {
            await transaction.CommitAsync(ct);
        }

        return inserted;
    }
}

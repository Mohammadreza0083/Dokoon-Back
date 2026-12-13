using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Payments.Application.Refunds;
using Dokoon.Modules.Payments.Domain.Refunds;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Payments.Infrastructure;

public sealed class RefundStore(PaymentsDbContext db) : IAdminRefundStore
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

    public async Task<bool> TryAddAsync(Refund refund, CancellationToken ct)
        => await db.Database.ExecuteSqlAsync($"""
            INSERT INTO payments.refunds (id, payment_id, order_id, amount_toman, reason, status, created_at, updated_at)
            VALUES ({refund.Id}, {refund.PaymentId}, {refund.OrderId}, {refund.AmountToman}, {refund.Reason},
                {refund.Status.ToString()}, {refund.CreatedAt}, {refund.UpdatedAt})
            ON CONFLICT (payment_id) DO NOTHING
            """, ct) == 1;
}

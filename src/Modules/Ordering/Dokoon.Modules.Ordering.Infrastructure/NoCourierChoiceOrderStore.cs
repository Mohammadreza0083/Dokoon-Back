using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Ordering.Application.CustomerOrders;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class NoCourierChoiceOrderStore(OrderingDbContext db) : INoCourierChoiceOrderStore
{
    public async Task<Order?> LockAsync(Guid orderId, Guid? customerUserId, CancellationToken ct)
    {
        var owner = customerUserId.GetValueOrDefault();
        var scoped = customerUserId.HasValue;
        var ids = await db.Database.SqlQuery<Guid>($"""
            SELECT id AS "Value" FROM ordering.orders
            WHERE id = {orderId} AND (NOT {scoped} OR customer_user_id = {owner})
            FOR UPDATE
            """).ToArrayAsync(ct);
        return ids.Length == 0 ? null : await db.Orders.AsSplitQuery().SingleAsync(order => order.Id == ids[0], ct);
    }
}

public sealed class NoCourierChoiceConsumer(OrderingDbContext db, INoCourierChoiceOrderStore orders)
    : IIntegrationEventConsumer<NoCourierChoiceClaimed>
{
    public async Task HandleAsync(NoCourierChoiceClaimed claim, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(claim);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var order = await orders.LockAsync(claim.OrderId, null, ct);
        if (order is null || order.ApplyNoCourierChoice(claim.EventId, claim.Choice, claim.OccurredAt).IsFailure)
        {
            return;
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}

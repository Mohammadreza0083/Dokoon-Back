using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Ordering.Application.Abstractions;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.Modules.Payments.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Ordering.Infrastructure;

/// <summary>Applies the payment module's outcome events to the order that owns the payment.</summary>
public sealed class PaymentEventConsumers(OrderingDbContext db, IAcceptDeadlinePolicy deadlinePolicy, IRefundCoverage coverage)
    : IIntegrationEventConsumer<PaymentSucceeded>, IIntegrationEventConsumer<PaymentFailed>,
        IIntegrationEventConsumer<PaymentRefunded>
{
    public async Task HandleAsync(PaymentSucceeded integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var order = await db.Orders.SingleOrDefaultAsync(value => value.Id == integrationEvent.OrderId, ct);
        if (order is null || order.PaidPaymentId == integrationEvent.PaymentId)
        {
            return;
        }

        var paid = order.MarkPaid(integrationEvent.PaymentId,
            TimeSpan.FromSeconds(deadlinePolicy.AcceptTimeoutSec), integrationEvent.OccurredAt);
        if (paid.IsFailure)
        {
            order.RecordOrphanedPayment(integrationEvent.PaymentId, integrationEvent.AmountToman,
                integrationEvent.OccurredAt);
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task HandleAsync(PaymentFailed integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var order = await db.Orders.SingleOrDefaultAsync(value => value.Id == integrationEvent.OrderId, ct);
        if (order is null)
        {
            return;
        }

        order.MarkPaymentAttemptFailed();
        await db.SaveChangesAsync(ct);
    }

    public async Task HandleAsync(PaymentRefunded integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var order = await db.Orders.SingleOrDefaultAsync(value => value.Id == integrationEvent.OrderId, ct);
        if (order is null)
        {
            return;
        }

        if (order.PaidPaymentId != integrationEvent.PaymentId
            || !await coverage.IsFullyRefundedAsync(integrationEvent.PaymentId, order.Id, ct))
        {
            return;
        }

        order.MarkRefunded();
        await db.SaveChangesAsync(ct);
    }
}

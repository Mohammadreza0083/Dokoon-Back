using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Domain.Refunds;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Payments.Infrastructure;

public sealed class RefundTriggers(PaymentsDbContext db, RefundStore refunds, IOrderPaymentView orders, TimeProvider clock)
    : IIntegrationEventConsumer<OrderCanceled>, IIntegrationEventConsumer<OrderExpired>,
        IIntegrationEventConsumer<OrderStatusChanged>, IIntegrationEventConsumer<OrderPaymentOrphaned>,
        IIntegrationEventConsumer<OrderPickupRefundRequested>
{
    public async Task HandleAsync(OrderPickupRefundRequested integrationEvent, CancellationToken ct)
    {
        await refunds.TryAddAsync(Refund.Request(integrationEvent.PaymentId, integrationEvent.OrderId,
            integrationEvent.AmountToman, Refund.PickupReason, clock.GetUtcNow()), ct);
    }

    public Task HandleAsync(OrderCanceled integrationEvent, CancellationToken ct)
        => RequestAsync(integrationEvent.OrderId, null, "canceled", ct);

    public async Task HandleAsync(OrderExpired integrationEvent, CancellationToken ct)
    {
        // Payment-deadline expiry can race settlement. Ordering reports that payment as orphaned.
        var order = (await orders.GetAsync([integrationEvent.OrderId], ct)).SingleOrDefault();
        if (order?.PaymentStatus is "paid" or "refunded")
        {
            await RequestAsync(integrationEvent.OrderId, null, "expired", ct);
        }
    }

    public Task HandleAsync(OrderStatusChanged integrationEvent, CancellationToken ct)
        => integrationEvent.Status == "REJECTED"
            ? RequestAsync(integrationEvent.OrderId, null, "rejected", ct)
            : Task.CompletedTask;

    public Task HandleAsync(OrderPaymentOrphaned integrationEvent, CancellationToken ct)
        => RequestAsync(integrationEvent.OrderId, integrationEvent.PaymentId, "orphan", ct);

    private async Task RequestAsync(Guid orderId, Guid? paymentId, string reason, CancellationToken ct)
    {
        var payments = db.Payments.AsNoTracking()
            .Where(payment => payment.OrderId == orderId && payment.Status == PaymentStatus.Succeeded);
        if (paymentId is { } id)
        {
            payments = payments.Where(payment => payment.Id == id);
        }

        foreach (var payment in await payments.OrderBy(value => value.Id).ToListAsync(ct))
        {
            await refunds.TryAddAsync(Refund.Request(payment.Id, payment.OrderId, payment.AmountToman, reason,
                clock.GetUtcNow()), ct);
        }
    }
}

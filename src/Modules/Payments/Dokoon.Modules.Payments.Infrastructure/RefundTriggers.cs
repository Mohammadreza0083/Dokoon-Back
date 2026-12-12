// TDD skeleton (E8)
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Ordering.Contracts;

namespace Dokoon.Modules.Payments.Infrastructure;

public sealed class RefundTriggers : IIntegrationEventConsumer<OrderCanceled>, IIntegrationEventConsumer<OrderExpired>,
    IIntegrationEventConsumer<OrderStatusChanged>, IIntegrationEventConsumer<OrderPaymentOrphaned>
{
    public Task HandleAsync(OrderCanceled integrationEvent, CancellationToken ct) => throw new NotImplementedException();

    public Task HandleAsync(OrderExpired integrationEvent, CancellationToken ct) => throw new NotImplementedException();

    public Task HandleAsync(OrderStatusChanged integrationEvent, CancellationToken ct) => throw new NotImplementedException();

    public Task HandleAsync(OrderPaymentOrphaned integrationEvent, CancellationToken ct) => throw new NotImplementedException();
}

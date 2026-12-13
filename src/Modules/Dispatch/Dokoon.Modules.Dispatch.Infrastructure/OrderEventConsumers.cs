// TDD skeleton (E7)
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Ordering.Contracts;

namespace Dokoon.Modules.Dispatch.Infrastructure;


public sealed class OrderEventConsumers :
    IIntegrationEventConsumer<OrderStatusChanged>,
    IIntegrationEventConsumer<OrderCanceled>,
    IIntegrationEventConsumer<OrderExpired>
{
    public Task HandleAsync(OrderStatusChanged integrationEvent, CancellationToken ct) => throw new NotImplementedException();

    public Task HandleAsync(OrderCanceled integrationEvent, CancellationToken ct) => throw new NotImplementedException();

    public Task HandleAsync(OrderExpired integrationEvent, CancellationToken ct) => throw new NotImplementedException();
}

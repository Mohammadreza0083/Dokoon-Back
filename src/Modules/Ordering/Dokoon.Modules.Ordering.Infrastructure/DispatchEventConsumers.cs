// TDD skeleton (E7)
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Dispatch.Contracts;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class DispatchEventConsumers :
    IIntegrationEventConsumer<CourierAssigned>,
    IIntegrationEventConsumer<CourierReleased>,
    IIntegrationEventConsumer<DeliveryStageChanged>,
    IIntegrationEventConsumer<DeliveryPickedUp>,
    IIntegrationEventConsumer<DeliveryCompleted>
{
    public Task HandleAsync(CourierAssigned integrationEvent, CancellationToken ct)
        => throw new NotImplementedException();

    public Task HandleAsync(CourierReleased integrationEvent, CancellationToken ct)
        => throw new NotImplementedException();

    public Task HandleAsync(DeliveryStageChanged integrationEvent, CancellationToken ct)
        => throw new NotImplementedException();

    public Task HandleAsync(DeliveryPickedUp integrationEvent, CancellationToken ct)
        => throw new NotImplementedException();

    public Task HandleAsync(DeliveryCompleted integrationEvent, CancellationToken ct)
        => throw new NotImplementedException();
}

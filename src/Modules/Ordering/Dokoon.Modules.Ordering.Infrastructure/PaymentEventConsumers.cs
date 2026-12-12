// TDD skeleton (E8)
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Payments.Contracts;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class PaymentEventConsumers : IIntegrationEventConsumer<PaymentSucceeded>, IIntegrationEventConsumer<PaymentFailed>,
    IIntegrationEventConsumer<PaymentRefunded>
{
    public Task HandleAsync(PaymentSucceeded integrationEvent, CancellationToken ct) => throw new NotImplementedException();

    public Task HandleAsync(PaymentFailed integrationEvent, CancellationToken ct) => throw new NotImplementedException();

    public Task HandleAsync(PaymentRefunded integrationEvent, CancellationToken ct) => throw new NotImplementedException();
}

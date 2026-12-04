using Dokoon.SharedKernel;

namespace Dokoon.BuildingBlocks.Application.Events;

/// <summary>
/// Reacts to an event another module (or this one) wrote to its outbox. Delivery is at least once:
/// a handler must be idempotent (use the inbox with the event id) and must throw to ask for a retry.
/// </summary>
public interface IIntegrationEventConsumer<in TEvent> where TEvent : IDomainEvent
{
    Task HandleAsync(TEvent integrationEvent, CancellationToken ct);
}

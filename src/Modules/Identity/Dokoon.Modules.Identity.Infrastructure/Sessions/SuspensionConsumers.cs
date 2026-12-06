using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Inbox;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.Suspension;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Mediator;

namespace Dokoon.Modules.Identity.Infrastructure.Sessions;

/// <summary>The identity schema's inbox, used inside the command's transaction.</summary>
public sealed class IdentityMessageInbox(InboxGuard<IdentityDbContext> guard) : IMessageInbox
{
    public Task<bool> TryMarkProcessedAsync(Guid messageId, string consumer, CancellationToken ct)
        => guard.TryMarkProcessedAsync(messageId, consumer, ct);
}

/// <summary>
/// Turns <see cref="SubjectSuspended"/> into a <c>SuspendUserCommand</c> carrying the event id, so the
/// command's transaction, validation and inbox apply. A failed result throws so the outbox retries.
/// </summary>
public sealed class SubjectSuspendedConsumer(ISender sender) : IIntegrationEventConsumer<SubjectSuspended>
{
    public async Task HandleAsync(SubjectSuspended integrationEvent, CancellationToken ct)
    {
        var result = await sender.Send(new SuspendUserCommand(integrationEvent.UserId, integrationEvent.Reason, integrationEvent.EventId), ct);
        if (result.IsFailure)
        {
            throw new InvalidOperationException("The suspension event could not be applied.");
        }
    }
}

public sealed class SubjectReinstatedConsumer(ISender sender) : IIntegrationEventConsumer<SubjectReinstated>
{
    public async Task HandleAsync(SubjectReinstated integrationEvent, CancellationToken ct)
    {
        var result = await sender.Send(new ReinstateUserCommand(integrationEvent.UserId, integrationEvent.EventId), ct);
        if (result.IsFailure)
        {
            throw new InvalidOperationException("The reinstatement event could not be applied.");
        }
    }
}

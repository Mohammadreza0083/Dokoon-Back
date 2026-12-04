// TDD skeleton (E3): parameters are used by the implementation; remove this pragma with it.
#pragma warning disable CS9113
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Inbox;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Mediator;

namespace Dokoon.Modules.Identity.Infrastructure.Sessions;

/// <summary>The identity schema's inbox, used inside the command's transaction.</summary>
public sealed class IdentityMessageInbox(InboxGuard<IdentityDbContext> guard) : IMessageInbox
{
    public Task<bool> TryMarkProcessedAsync(Guid messageId, string consumer, CancellationToken ct)
        => throw new NotImplementedException();
}

/// <summary>
/// Turns <see cref="SubjectSuspended"/> into a <c>SuspendUserCommand</c> carrying the event id, so the
/// command's transaction, validation and inbox apply. A failed result throws so the outbox retries.
/// </summary>
public sealed class SubjectSuspendedConsumer(ISender sender) : IIntegrationEventConsumer<SubjectSuspended>
{
    public Task HandleAsync(SubjectSuspended integrationEvent, CancellationToken ct) => throw new NotImplementedException();
}

public sealed class SubjectReinstatedConsumer(ISender sender) : IIntegrationEventConsumer<SubjectReinstated>
{
    public Task HandleAsync(SubjectReinstated integrationEvent, CancellationToken ct) => throw new NotImplementedException();
}

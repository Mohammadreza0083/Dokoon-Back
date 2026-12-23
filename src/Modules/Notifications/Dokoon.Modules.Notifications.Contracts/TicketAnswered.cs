using Dokoon.SharedKernel;

namespace Dokoon.Modules.Notifications.Contracts;

public sealed record TicketAnswered(Guid EventId, DateTimeOffset OccurredAt, Guid TicketId, Guid OwnerId, string Role) : IDomainEvent;

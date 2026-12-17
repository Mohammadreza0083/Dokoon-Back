// TDD skeleton (E9)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Notifications.Domain;

public sealed record NotificationCreated(Guid EventId, DateTimeOffset OccurredAt, Guid NotificationId) : IDomainEvent;

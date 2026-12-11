// TDD skeleton (E5)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Onboarding.Contracts;

public interface IFleetManagerQuery
{
    Task<bool> IsManagerAsync(Guid userId, CancellationToken ct);
}

public sealed record CourierAccessRevoked(Guid EventId, DateTimeOffset OccurredAt, Guid UserId) : IDomainEvent;

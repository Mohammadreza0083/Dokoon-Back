// TDD skeleton (E5)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Onboarding.Contracts;

/// <summary>Who manages which fleet, for the /f sign-in and panel.</summary>
public interface IFleetManagerQuery
{
    Task<bool> IsManagerAsync(Guid userId, CancellationToken ct);
    Task<FleetSummary?> FleetOfAsync(Guid userId, CancellationToken ct);
}

/// <summary>Contract spelling of a fleet: taxi | motor_team, active | suspended.</summary>
public sealed record FleetSummary(Guid Id, string Name, string Type, string Status);

public sealed record CourierAccessRevoked(Guid EventId, DateTimeOffset OccurredAt, Guid UserId) : IDomainEvent;

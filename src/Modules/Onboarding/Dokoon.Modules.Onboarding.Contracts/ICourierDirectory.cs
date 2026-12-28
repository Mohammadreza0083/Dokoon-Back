using Dokoon.SharedKernel;

namespace Dokoon.Modules.Onboarding.Contracts;

public sealed record CourierDocumentExpiring(Guid EventId, DateTimeOffset OccurredAt, Guid UserId, Guid DocTypeId, DateOnly ExpiresAt, string Stage) : IDomainEvent;

public sealed record CourierCard(string Name, string VehicleType, Guid? FleetId, decimal? FleetCommissionRate = null);

public interface ICourierDirectory
{
    Task<bool> CanWorkAsync(Guid userId, CancellationToken ct);
    Task<CourierCard?> CardAsync(Guid userId, CancellationToken ct);
}

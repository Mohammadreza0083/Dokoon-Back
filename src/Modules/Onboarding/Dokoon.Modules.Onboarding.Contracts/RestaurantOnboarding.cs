// TDD skeleton (E5)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Onboarding.Contracts;

public sealed record RestaurantApplicationSubmitted(
    Guid EventId, DateTimeOffset OccurredAt, Guid UserId, string Name, string AddressText, double Lat, double Lng, Guid CityId, bool AllowCash) : IDomainEvent;

public sealed record RestaurantApplicationApproved(Guid EventId, DateTimeOffset OccurredAt, Guid UserId) : IDomainEvent;

public sealed record RestaurantApplicationRejected(Guid EventId, DateTimeOffset OccurredAt, Guid UserId) : IDomainEvent;

public sealed record PayoutInfo(string ShebaMasked, bool PendingShebaChange);

public interface IRestaurantPayoutInfo
{
    Task<PayoutInfo?> ForManagerAsync(Guid userId, CancellationToken ct);
}

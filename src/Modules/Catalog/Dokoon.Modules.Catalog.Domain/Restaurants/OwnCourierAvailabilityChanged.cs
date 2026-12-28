using Dokoon.SharedKernel;

namespace Dokoon.Modules.Catalog.Domain.Restaurants;

public sealed record OwnCourierAvailabilityChanged(Guid EventId, DateTimeOffset OccurredAt, Guid RestaurantId,
    Guid ActorUserId, bool Available, DateTimeOffset? UnavailableUntil, bool FallbackToLoghmechi) : IDomainEvent;

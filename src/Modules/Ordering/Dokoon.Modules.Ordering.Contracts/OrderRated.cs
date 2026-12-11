// TDD skeleton (E6)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Contracts;

public sealed record OrderRated(Guid EventId, DateTimeOffset OccurredAt, Guid RestaurantId, int RestaurantStars) : IDomainEvent;

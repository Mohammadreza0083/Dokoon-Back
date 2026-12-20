using Dokoon.SharedKernel;

namespace Dokoon.Modules.Reviews.Contracts;

public sealed record FoodRatingChanged(Guid EventId, DateTimeOffset OccurredAt, Guid FoodId, double Average, int Count) : IDomainEvent
{
    public long Revision { get; init; }
}

namespace Dokoon.Modules.Ordering.Contracts;

public sealed record RestaurantOrderVolume(int Orders, long Revenue);

public interface IRestaurantOrderVolumes
{
    Task<IReadOnlyDictionary<Guid, RestaurantOrderVolume>> SinceAsync(IReadOnlyCollection<Guid> restaurantIds,
        DateTimeOffset since, CancellationToken ct);
}

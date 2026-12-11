// TDD skeleton (E6)
using Dokoon.Modules.Ordering.Application.RestaurantOrders;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class RestaurantOrderStore : IRestaurantOrderStore
{
    public Task<RestaurantOrderForAcceptance?> GetOwnedAsync(Guid orderId, Guid restaurantId, CancellationToken ct)
        => throw new NotImplementedException();

    public Task<Result> AcceptAsync(Guid orderId, Guid restaurantId, int prepMinutes, int routeMinutes, DateTimeOffset at, CancellationToken ct)
        => throw new NotImplementedException();
}

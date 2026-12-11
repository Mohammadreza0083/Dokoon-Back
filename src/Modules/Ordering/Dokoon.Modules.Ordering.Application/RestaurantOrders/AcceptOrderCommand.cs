// TDD skeleton (E6)
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Ordering.Application.Abstractions;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.RestaurantOrders;

public sealed record RestaurantOrderForAcceptance(Guid Id, OrderStatus Status, GeoPoint RestaurantLocation,
    GeoPoint DeliveryLocation, DateTimeOffset AcceptDeadline);
public sealed record AcceptedOrder(Guid Id, OrderStatus Status, int EtaMin, int EtaMax);

public interface IRestaurantOrderStore
{
    Task<RestaurantOrderForAcceptance?> GetOwnedAsync(Guid orderId, Guid restaurantId, CancellationToken ct);

    Task<Result> AcceptAsync(Guid orderId, Guid restaurantId, int prepMinutes, int routeMinutes, DateTimeOffset at, CancellationToken ct);
}

public sealed record AcceptOrderCommand(Guid OrderId, Guid ManagerId, int PrepMinutes) : ICommand<Result<AcceptedOrder>>;
public sealed class AcceptOrderCommandValidator : AbstractValidator<AcceptOrderCommand>;

public sealed class AcceptOrderHandler(IRestaurantCatalog catalog, IRestaurantOrderStore orders, IRouteEstimator routes,
    TimeProvider clock) : ICommandHandler<AcceptOrderCommand, Result<AcceptedOrder>>
{
    public ValueTask<Result<AcceptedOrder>> Handle(AcceptOrderCommand command, CancellationToken cancellationToken)
    {
        _ = (catalog, orders, routes, clock);
        throw new NotImplementedException();
    }
}

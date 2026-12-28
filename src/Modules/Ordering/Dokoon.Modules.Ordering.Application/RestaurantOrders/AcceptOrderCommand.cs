using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Ordering.Application.Abstractions;
using Dokoon.Modules.Ordering.Domain;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.RestaurantOrders;

public sealed record RestaurantOrderForAcceptance(Guid Id, OrderStatus Status, GeoPoint RestaurantLocation,
    GeoPoint DeliveryLocation, DateTimeOffset AcceptDeadline, string Fulfillment = Order.Delivery);

/// <summary>What every restaurant action answers: enough for the contract's Order fields the panel uses.</summary>
public sealed record AcceptedOrder(Guid Id, OrderStatus Status, int EtaMin, int EtaMax,
    int? PrepMinutes = null, string? RejectReason = null, string? Fulfillment = null, string? CourierMode = null);

public interface IRestaurantOrderStore
{
    Task<RestaurantOrderForAcceptance?> GetOwnedAsync(Guid orderId, Guid restaurantId, CancellationToken ct);

    Task<Result> AcceptAsync(Guid orderId, Guid restaurantId, int prepMinutes, int routeMinutes, DateTimeOffset at, CancellationToken ct);

    Task<Result<Order>> ExtendAsync(Guid orderId, Guid restaurantId, int addMinutes, DateTimeOffset at, CancellationToken ct);

    Task<Result<Order>> RejectAsync(Guid orderId, Guid restaurantId, string reasonId, string label, DateTimeOffset at, CancellationToken ct);

    Task<Result<Order>> CancelPreparingAsync(Guid orderId, Guid restaurantId, string reasonId, string label, DateTimeOffset at, CancellationToken ct);

    Task<Result<Order>> MarkReadyAsync(Guid orderId, Guid restaurantId, string? courier, DateTimeOffset at, CancellationToken ct);

    Task<Result<Order>> HandOverAsync(Guid orderId, Guid restaurantId, DateTimeOffset at, CancellationToken ct);

    Task<Result<Order>> DeliverByRestaurantAsync(Guid orderId, Guid restaurantId, long? cashCollected, DateTimeOffset at,
        CancellationToken ct);

    /// <summary>One page (take rows) of a tab, plus one extra row to know whether more exist.</summary>
    Task<IReadOnlyList<Order>> ListAsync(Guid restaurantId, string tab, BuildingBlocks.Application.Paging.CursorPosition? after,
        DateTimeOffset? from, DateTimeOffset? to, int take, CancellationToken ct);

    Task<Order?> FindOwnedAsync(Guid orderId, Guid restaurantId, CancellationToken ct);
}

public sealed record AcceptOrderCommand(Guid OrderId, Guid ManagerId, int PrepMinutes) : ICommand<Result<AcceptedOrder>>;

public sealed class AcceptOrderCommandValidator : AbstractValidator<AcceptOrderCommand>
{
    public AcceptOrderCommandValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.ManagerId).NotEmpty();
        RuleFor(command => command.PrepMinutes).InclusiveBetween(5, 120);
    }
}

public sealed class AcceptOrderHandler(IRestaurantCatalog catalog, IRestaurantOrderStore orders, IRouteEstimator routes,
    TimeProvider clock) : ICommandHandler<AcceptOrderCommand, Result<AcceptedOrder>>
{
    public async ValueTask<Result<AcceptedOrder>> Handle(AcceptOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var restaurantId = await catalog.RestaurantOfManagerAsync(command.ManagerId, cancellationToken);
        if (restaurantId is null)
        {
            return CommonErrors.Forbidden;
        }

        var order = await orders.GetOwnedAsync(command.OrderId, restaurantId.Value, cancellationToken);
        if (order is null)
        {
            return CommonErrors.NotFound;
        }

        var now = clock.GetUtcNow();
        if (now >= order.AcceptDeadline)
        {
            return OrderingErrors.OrderExpired;
        }

        var routeMinutes = order.Fulfillment == Order.Pickup
            ? 0
            : await routes.EstimateMinutesAsync(order.RestaurantLocation, order.DeliveryLocation, cancellationToken);
        var accepted = await orders.AcceptAsync(command.OrderId, restaurantId.Value, command.PrepMinutes, routeMinutes, now,
            cancellationToken);
        return accepted.IsFailure
            ? accepted.Error
            : new AcceptedOrder(command.OrderId, OrderStatus.Preparing, command.PrepMinutes + routeMinutes,
                command.PrepMinutes + routeMinutes + 10, command.PrepMinutes);
    }
}

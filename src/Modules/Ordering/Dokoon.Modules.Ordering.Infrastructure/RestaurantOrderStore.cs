using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Ordering.Application.RestaurantOrders;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class RestaurantOrderStore(OrderingDbContext db, IRestaurantCatalog catalog) : IRestaurantOrderStore, ICourierRescueOrderStore
{
    private static readonly OrderStatus[] ReadyOrWay = [OrderStatus.Ready, OrderStatus.OnTheWay];
    private static readonly OrderStatus[] History =
        [OrderStatus.Delivered, OrderStatus.Rejected, OrderStatus.Expired, OrderStatus.CanceledByCustomer];

    // An online order belongs in the restaurant queue and history only after it has been paid.
    private IQueryable<Order> RestaurantOrders(Guid restaurantId)
        => db.Orders.Where(order => order.RestaurantId == restaurantId
            && (order.PayMethod != Order.Online || order.PaidPaymentId != null));

    public async Task<RestaurantOrderForAcceptance?> GetOwnedAsync(Guid orderId, Guid restaurantId, CancellationToken ct)
    {
        if (!await VisibleAsync(restaurantId, ct))
        {
            return null;
        }

        var row = await RestaurantOrders(restaurantId).AsNoTracking()
            .Where(order => order.Id == orderId)
            .Select(order => new
            {
                order.Id,
                order.Status,
                order.Fulfillment,
                order.RestaurantLat,
                order.RestaurantLng,
                order.Address.Location,
                order.AcceptDeadline,
            })
            .SingleOrDefaultAsync(ct);
        return row is null
            ? null
            : new RestaurantOrderForAcceptance(row.Id, row.Status,
                GeoPoint.Create(row.RestaurantLat, row.RestaurantLng).Value, row.Location, row.AcceptDeadline,
                row.Fulfillment);
    }

    public async Task<Result> AcceptAsync(Guid orderId, Guid restaurantId, int prepMinutes, int routeMinutes,
        DateTimeOffset at, CancellationToken ct)
    {
        var owned = await OwnedTrackedAsync(orderId, restaurantId, ct);
        return owned.IsFailure ? owned.Error : owned.Value.Accept(prepMinutes, routeMinutes, at);
    }

    public async Task<Result<Order>> ExtendAsync(Guid orderId, Guid restaurantId, int addMinutes, DateTimeOffset at,
        CancellationToken ct)
    {
        var owned = await OwnedTrackedAsync(orderId, restaurantId, ct);
        if (owned.IsFailure)
        {
            return owned.Error;
        }

        var extended = owned.Value.Extend(addMinutes, at);
        return extended.IsFailure ? extended.Error : owned.Value;
    }

    public async Task<Result<Order>> RejectAsync(Guid orderId, Guid restaurantId, string reasonId, string label,
        DateTimeOffset at, CancellationToken ct)
    {
        var owned = await OwnedTrackedAsync(orderId, restaurantId, ct);
        if (owned.IsFailure)
        {
            return owned.Error;
        }

        // The restaurant contract has one route: reject a new order, or cancel one that is being prepared.
        var rejected = owned.Value.Status == OrderStatus.Preparing
            ? owned.Value.CancelByRestaurant(reasonId, label, at)
            : owned.Value.Reject(reasonId, label, at);
        return rejected.IsFailure ? rejected.Error : owned.Value;
    }

    public async Task<Result<Order>> CancelPreparingAsync(Guid orderId, Guid restaurantId, string reasonId, string label,
        DateTimeOffset at, CancellationToken ct)
    {
        var owned = await OwnedTrackedAsync(orderId, restaurantId, ct);
        if (owned.IsFailure)
        {
            return owned.Error;
        }

        var canceled = owned.Value.CancelByRestaurant(reasonId, label, at);
        return canceled.IsFailure ? canceled.Error : owned.Value;
    }

    public async Task<Result<Order>> MarkReadyAsync(Guid orderId, Guid restaurantId, string? courier, DateTimeOffset at, CancellationToken ct)
    {
        var owned = await OwnedTrackedAsync(orderId, restaurantId, ct);
        if (owned.IsFailure)
        {
            return owned.Error;
        }

        // Resolve the restaurant default only for legacy delivery rows. New orders carry their placement snapshot.
        if (courier is null && owned.Value.Fulfillment != Order.Pickup && owned.Value.CourierMode is null
            && await catalog.GetForCheckoutAsync(restaurantId, ct) is { } restaurant)
        {
            courier = restaurant.DefaultCourier;
        }

        var ready = owned.Value.MarkReady(courier, at);
        return ready.IsFailure ? ready.Error : owned.Value;
    }

    public async Task<Result<Order>> HandOverAsync(Guid orderId, Guid restaurantId, DateTimeOffset at, CancellationToken ct)
    {
        var owned = await OwnedTrackedAsync(orderId, restaurantId, ct);
        if (owned.IsFailure)
        {
            return owned.Error;
        }

        var handedOver = owned.Value.HandOver(at);
        return handedOver.IsFailure ? handedOver.Error : owned.Value;
    }

    public async Task<Result<Order>> DeliverByRestaurantAsync(Guid orderId, Guid restaurantId, long? cashCollected,
        DateTimeOffset at, CancellationToken ct)
    {
        var owned = await OwnedTrackedAsync(orderId, restaurantId, ct);
        if (owned.IsFailure)
        {
            return owned.Error;
        }

        var delivered = owned.Value.Fulfillment == Order.Pickup
            ? owned.Value.HandOver(at)
            : owned.Value.DeliverByRestaurant(cashCollected, at);
        return delivered.IsFailure ? delivered.Error : owned.Value;
    }

    public async Task<IReadOnlyList<Order>> ListAsync(Guid restaurantId, string tab, CursorPosition? after,
        DateTimeOffset? from, DateTimeOffset? to, int take, CancellationToken ct)
    {
        var source = RestaurantOrders(restaurantId).AsNoTracking();
        var descending = tab == "history";
        source = tab switch
        {
            "new" => source.Where(order => order.Status == OrderStatus.Placed),
            "prep" => source.Where(order => order.Status == OrderStatus.Preparing),
            "ready_or_way" => source.Where(order => ReadyOrWay.Contains(order.Status)),
            _ => source.Where(order => History.Contains(order.Status)),
        };
        if (from is { } start)
        {
            source = source.Where(order => order.PlacedAt >= start);
        }

        if (to is { } end)
        {
            source = source.Where(order => order.PlacedAt < end);
        }

        if (after is { } cursor)
        {
            source = descending
                ? source.Where(order => order.PlacedAt < cursor.SortKey
                    || (order.PlacedAt == cursor.SortKey && order.Id.CompareTo(cursor.Id) < 0))
                : source.Where(order => order.PlacedAt > cursor.SortKey
                    || (order.PlacedAt == cursor.SortKey && order.Id.CompareTo(cursor.Id) > 0));
        }

        source = descending
            ? source.OrderByDescending(order => order.PlacedAt).ThenByDescending(order => order.Id)
            : source.OrderBy(order => order.PlacedAt).ThenBy(order => order.Id);
        return await source.Take(take).ToArrayAsync(ct);
    }

    public Task<Order?> FindOwnedAsync(Guid orderId, Guid restaurantId, CancellationToken ct)
        => RestaurantOrders(restaurantId).AsNoTracking().SingleOrDefaultAsync(order => order.Id == orderId, ct);

    private async Task<Result<Order>> OwnedTrackedAsync(Guid orderId, Guid restaurantId, CancellationToken ct)
    {
        if (!await VisibleAsync(restaurantId, ct))
        {
            return CommonErrors.Forbidden;
        }

        var order = await LockOwnedAsync(orderId, restaurantId, ct);
        return order is null ? CommonErrors.NotFound : order;
    }

    public async Task<Order?> LockOwnedAsync(Guid orderId, Guid restaurantId, CancellationToken ct)
    {
        var ids = await db.Database.SqlQuery<Guid>($"""
            SELECT id AS "Value" FROM ordering.orders
            WHERE id = {orderId} AND restaurant_id = {restaurantId}
            FOR UPDATE
            """).ToArrayAsync(ct);
        return ids.Length == 0 ? null : await RestaurantOrders(restaurantId).AsSplitQuery().SingleOrDefaultAsync(order => order.Id == orderId, ct);
    }

    /// <summary>A suspended or deleted restaurant can no longer act, whatever the orders say.</summary>
    private async Task<bool> VisibleAsync(Guid restaurantId, CancellationToken ct)
        => await catalog.IsVisibleAsync(restaurantId, ct);
}

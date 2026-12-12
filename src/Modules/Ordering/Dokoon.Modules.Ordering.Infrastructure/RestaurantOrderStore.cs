using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Ordering.Application.RestaurantOrders;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class RestaurantOrderStore(OrderingDbContext db) : IRestaurantOrderStore
{
    private static readonly OrderStatus[] ReadyOrWay = [OrderStatus.Ready, OrderStatus.OnTheWay];
    private static readonly OrderStatus[] History =
        [OrderStatus.Delivered, OrderStatus.Rejected, OrderStatus.Expired, OrderStatus.CanceledByCustomer];

    public async Task<RestaurantOrderForAcceptance?> GetOwnedAsync(Guid orderId, Guid restaurantId, CancellationToken ct)
    {
        var row = await db.Orders.AsNoTracking()
            .Where(order => order.Id == orderId && order.RestaurantId == restaurantId)
            .Select(order => new
            {
                order.Id,
                order.Status,
                order.RestaurantLat,
                order.RestaurantLng,
                order.Address.Location,
                order.AcceptDeadline,
            })
            .SingleOrDefaultAsync(ct);
        return row is null
            ? null
            : new RestaurantOrderForAcceptance(row.Id, row.Status,
                GeoPoint.Create(row.RestaurantLat, row.RestaurantLng).Value, row.Location, row.AcceptDeadline);
    }

    public async Task<Result> AcceptAsync(Guid orderId, Guid restaurantId, int prepMinutes, int routeMinutes,
        DateTimeOffset at, CancellationToken ct)
    {
        var order = await OwnedTrackedAsync(orderId, restaurantId, ct);
        return order is null ? CommonErrors.NotFound : order.Accept(prepMinutes, routeMinutes, at);
    }

    public async Task<Result<Order>> ExtendAsync(Guid orderId, Guid restaurantId, int addMinutes, DateTimeOffset at,
        CancellationToken ct)
    {
        var order = await OwnedTrackedAsync(orderId, restaurantId, ct);
        if (order is null)
        {
            return CommonErrors.NotFound;
        }

        var extended = order.Extend(addMinutes, at);
        return extended.IsFailure ? extended.Error : order;
    }

    public async Task<Result<Order>> RejectAsync(Guid orderId, Guid restaurantId, string reasonId, string label,
        DateTimeOffset at, CancellationToken ct)
    {
        var order = await OwnedTrackedAsync(orderId, restaurantId, ct);
        if (order is null)
        {
            return CommonErrors.NotFound;
        }

        var rejected = order.Reject(reasonId, label, at);
        return rejected.IsFailure ? rejected.Error : order;
    }

    public async Task<Result<Order>> CancelPreparingAsync(Guid orderId, Guid restaurantId, string reasonId, string label,
        DateTimeOffset at, CancellationToken ct)
    {
        var order = await OwnedTrackedAsync(orderId, restaurantId, ct);
        if (order is null)
        {
            return CommonErrors.NotFound;
        }

        var canceled = order.CancelByRestaurant(reasonId, label, at);
        return canceled.IsFailure ? canceled.Error : order;
    }

    public async Task<Result<Order>> MarkReadyAsync(Guid orderId, Guid restaurantId, DateTimeOffset at, CancellationToken ct)
    {
        var order = await OwnedTrackedAsync(orderId, restaurantId, ct);
        if (order is null)
        {
            return CommonErrors.NotFound;
        }

        var ready = order.MarkReady(at);
        return ready.IsFailure ? ready.Error : order;
    }

    public async Task<Result<Order>> HandOverAsync(Guid orderId, Guid restaurantId, DateTimeOffset at, CancellationToken ct)
    {
        var order = await OwnedTrackedAsync(orderId, restaurantId, ct);
        if (order is null)
        {
            return CommonErrors.NotFound;
        }

        var handedOver = order.HandOver(at);
        return handedOver.IsFailure ? handedOver.Error : order;
    }

    public async Task<IReadOnlyList<Order>> ListAsync(Guid restaurantId, string tab, CursorPosition? after,
        DateTimeOffset? from, DateTimeOffset? to, int take, CancellationToken ct)
    {
        var source = db.Orders.AsNoTracking().Where(order => order.RestaurantId == restaurantId);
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
        => db.Orders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == orderId && o.RestaurantId == restaurantId, ct);

    private Task<Order?> OwnedTrackedAsync(Guid orderId, Guid restaurantId, CancellationToken ct)
        => db.Orders.SingleOrDefaultAsync(order => order.Id == orderId && order.RestaurantId == restaurantId, ct);
}

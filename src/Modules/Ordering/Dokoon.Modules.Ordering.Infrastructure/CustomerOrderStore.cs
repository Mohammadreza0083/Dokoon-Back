using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Ordering.Application.CustomerOrders;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class CustomerOrderStore(OrderingDbContext db) : ICustomerOrderStore
{
    internal static readonly OrderStatus[] ActiveStatuses =
        [OrderStatus.PendingPayment, OrderStatus.Placed, OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.OnTheWay];

    public async Task<CustomerOrderForChanges?> GetOwnedAsync(Guid orderId, Guid userId, CancellationToken ct)
        => await db.Orders.AsNoTracking().Where(order => order.Id == orderId && order.CustomerUserId == userId)
            .Select(order => new CustomerOrderForChanges(order.Id, order.RestaurantId, order.Status, null, order.RatedAt,
                db.OrderReports.Count(report => report.OrderId == order.Id)))
            .SingleOrDefaultAsync(ct);

    public async Task<Result<CustomerOrderChange>> CancelAsync(Guid orderId, Guid userId, string reasonId, string? text,
        DateTimeOffset at, CancellationToken ct)
    {
        var order = await db.Orders.SingleOrDefaultAsync(o => o.Id == orderId && o.CustomerUserId == userId, ct);
        if (order is null)
        {
            return CommonErrors.NotFound;
        }

        var canceled = order.CancelByCustomer(reasonId, text, at);
        return canceled.IsSuccess ? new CustomerOrderChange(order.Id, order.Status, order.Step) : canceled.Error;
    }

    public async Task<Guid> AddRatingAsync(OrderRating rating, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(rating);
        var order = await db.Orders.SingleAsync(o => o.Id == rating.OrderId, ct);
        order.MarkRated(rating.RestaurantStars, rating.At);
        var entry = new OrderRatingEntry
        {
            Id = Ids.New(),
            OrderId = rating.OrderId,
            UserId = rating.UserId,
            RestaurantStars = rating.RestaurantStars,
            CourierStars = rating.CourierStars,
            Text = rating.Text,
            At = rating.At,
        };
        db.OrderRatings.Add(entry);
        return entry.Id;
    }

    public Task<Guid> AddReportAsync(OrderReport report, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(report);
        var entry = new OrderReportEntry
        {
            Id = Ids.New(),
            OrderId = report.OrderId,
            UserId = report.UserId,
            TypeId = report.TypeId,
            Text = report.Text,
            PhotoUploadIds = report.PhotoUploadIds,
            At = report.At,
        };
        db.OrderReports.Add(entry);
        return Task.FromResult(entry.Id);
    }

    public async Task<IReadOnlyList<Order>> ListAsync(Guid userId, bool active, CursorPosition? after, int take,
        CancellationToken ct)
    {
        var source = db.Orders.AsNoTracking().Where(order => order.CustomerUserId == userId);
        source = active
            ? source.Where(order => ActiveStatuses.Contains(order.Status))
            : source.Where(order => !ActiveStatuses.Contains(order.Status));
        if (after is { } cursor)
        {
            source = source.Where(order => order.PlacedAt < cursor.SortKey
                || (order.PlacedAt == cursor.SortKey && order.Id.CompareTo(cursor.Id) < 0));
        }

        return await source.OrderByDescending(order => order.PlacedAt).ThenByDescending(order => order.Id).Take(take)
            .ToArrayAsync(ct);
    }

    public Task<Order?> FindOwnedAsync(Guid orderId, Guid userId, CancellationToken ct)
        => db.Orders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == orderId && o.CustomerUserId == userId, ct);
}

/// <summary>Counts the caller's live orders for /app/config.</summary>
public sealed class ActiveOrders(OrderingDbContext db) : IActiveOrders
{
    public Task<int> CountAsync(Guid userId, CancellationToken ct)
        => db.Orders.CountAsync(
            order => order.CustomerUserId == userId && CustomerOrderStore.ActiveStatuses.Contains(order.Status), ct);
}

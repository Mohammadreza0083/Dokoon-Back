using Dokoon.Modules.Ordering.Application.Admin;
using Dokoon.Modules.Ordering.Application.RestaurantOrders;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Ordering.Infrastructure.Persistence;

public sealed class AdminOrderStore(OrderingDbContext db) : IAdminOrderStore
{
    private static readonly TimeZoneInfo Tehran = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");

    public async Task<AdminOrderPage> ListAsync(Guid? cityId, AdminOrderFilter filter, CancellationToken ct)
    {
        var query = Scoped(cityId, false);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var number = NormalizeNumber(filter.Search.Trim());
            var phone = PhoneNumber.Create(filter.Search);
            var canonical = phone.IsSuccess ? phone.Value.Value : string.Empty;
            query = query.Where(order => order.Number == number || order.RecipientPhone == canonical);
        }

        if (filter.Status is not null)
        {
            var statuses = AdminOrderText.Statuses(filter.Status);
            query = query.Where(order => statuses.Contains(order.Status));
        }

        if (filter.FulfillmentType is { } fulfillment)
        {
            var value = fulfillment.ToLowerInvariant();
            query = query.Where(order => order.Fulfillment == value);
        }

        if (filter.DeliveryProvider is { } provider)
        {
            var value = provider == "LOGHMECHI" ? Order.CourierLoghmechi : Order.CourierOwn;
            query = query.Where(order => order.CourierMode == value);
        }

        if (filter.RestaurantId is { } restaurant)
        {
            query = query.Where(order => order.RestaurantId == restaurant);
        }

        if (filter.From is { } from)
        {
            var boundary = StartOfDay(from);
            query = query.Where(order => order.PlacedAt >= boundary);
        }

        if (filter.To is { } to)
        {
            var boundary = StartOfDay(to.AddDays(1));
            query = query.Where(order => order.PlacedAt < boundary);
        }

        var count = await query.CountAsync(ct);
        var found = await query.OrderByDescending(row => row.PlacedAt).ThenByDescending(row => row.Id)
            .Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize)
            .Select(row => new
            {
                row.Id,
                row.Number,
                row.PlacedAt,
                row.RestaurantId,
                row.RestaurantName,
                row.RecipientPhone,
                row.Status,
                row.Fulfillment,
                row.CourierMode,
                row.PayMethod,
                row.Total,
            }).ToArrayAsync(ct);
        var items = found.Select(row => new AdminOrderRow(row.Id, row.Number, row.PlacedAt,
            new AdminNamedEntity(row.RestaurantId, row.RestaurantName), RestaurantOrderText.MaskPhone(row.RecipientPhone),
            AdminOrderText.Status(row.Status), row.Fulfillment.ToUpperInvariant(), AdminOrderText.Provider(row.CourierMode),
            row.PayMethod.ToUpperInvariant(), row.Total)).ToArray();
        return new AdminOrderPage(filter.Page, filter.PageSize, count, items);
    }

    public async Task<IReadOnlyList<Order>> LiveAsync(Guid? cityId, int take, CancellationToken ct)
        => await Scoped(cityId, false).Where(order => order.Status == OrderStatus.PendingPayment
                || order.Status == OrderStatus.Placed || order.Status == OrderStatus.Accepted
                || order.Status == OrderStatus.Preparing || order.Status == OrderStatus.Ready || order.Status == OrderStatus.OnTheWay)
            .OrderBy(order => order.PlacedAt).ThenBy(order => order.Id).Take(take).AsSplitQuery().ToArrayAsync(ct);

    public Task<Order?> GetAsync(Guid id, Guid? cityId, bool tracked, CancellationToken ct)
        => Scoped(cityId, tracked).AsSplitQuery().SingleOrDefaultAsync(order => order.Id == id, ct);

    public async Task<IReadOnlyList<AdminOrderCall>> CallsAsync(Guid orderId, CancellationToken ct)
        => await db.AdminOrderCalls.AsNoTracking().Where(call => call.OrderId == orderId)
            .OrderByDescending(call => call.At).ThenByDescending(call => call.Id).Take(100).ToArrayAsync(ct);

    public void AddCall(AdminOrderCall call) => db.AdminOrderCalls.Add(call);

    private IQueryable<Order> Scoped(Guid? cityId, bool tracked)
    {
        var rows = tracked ? db.Orders : db.Orders.AsNoTracking();
        return cityId is { } city ? rows.Where(order => order.Address.CityId == city) : rows;
    }

    private static DateTimeOffset StartOfDay(DateOnly day)
        => TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), Tehran);

    private static string NormalizeNumber(string value) => string.Concat(value.Select(character => character switch
    {
        >= '\u06F0' and <= '\u06F9' => (char)('0' + character - '\u06F0'),
        >= '\u0660' and <= '\u0669' => (char)('0' + character - '\u0660'),
        _ => character,
    }));
}

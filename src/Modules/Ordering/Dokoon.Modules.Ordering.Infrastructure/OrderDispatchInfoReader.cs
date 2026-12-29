using System.Buffers.Binary;
using System.Security.Cryptography;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Ordering.Application.RestaurantOrders;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Ordering.Infrastructure;

/// <summary>
/// The read model Dispatch uses to prepare an offer or an active delivery. Restaurant contact data
/// comes from Catalog. The customer area comes from the public city directory, using the order's
/// stored city ID. The full address and customer contact details are available for active deliveries.
/// </summary>
public sealed class OrderDispatchInfoReader(OrderingDbContext db, IRestaurantCatalog catalog, IPublicCityNames cityNames)
    : IOrderDispatchInfo, IOrderDispatchCityLookup
{
    public async Task<IReadOnlyList<Guid>> OrderIdsInCityAsync(IReadOnlyCollection<Guid> orderIds, Guid cityId, CancellationToken ct)
        => await db.Orders.AsNoTracking()
            .Where(order => orderIds.Contains(order.Id) && order.Address.CityId == cityId)
            .Select(order => order.Id).ToArrayAsync(ct);

    public async Task<OrderDispatchInfo?> GetAsync(Guid orderId, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(value => value.Id == orderId, ct);
        if (order is null)
        {
            return null;
        }

        var restaurant = await catalog.OrderInfoAsync(order.RestaurantId, ct);
        var customerArea = await cityNames.GetNameAsync(order.Address.CityId, ct) ?? string.Empty;
        // The persisted line key is stable across reads and distinguishes repeated food ids.
        var lines = await db.Orders.AsNoTracking()
            .Where(value => value.Id == orderId)
            .SelectMany(value => value.Lines)
            .OrderBy(line => EF.Property<int>(line, "Id"))
            .Select(line => new
            {
                Key = EF.Property<int>(line, "Id"),
                line.Title,
                line.Qty,
                line.Options,
            })
            .ToListAsync(ct);
        return new OrderDispatchInfo(
            OrderId: order.Id,
            Number: order.Number,
            Status: order.Status.ToContract(),
            RestaurantId: order.RestaurantId,
            RestaurantName: restaurant?.Name ?? order.RestaurantName,
            RestaurantAddress: restaurant?.Address ?? string.Empty,
            RestaurantPhone: restaurant?.Phone ?? string.Empty,
            RestaurantLocation: order.RestaurantLocation,
            RestaurantArea: RestaurantOrderText.Area(restaurant?.Address ?? string.Empty),
            CustomerName: order.RecipientName,
            CustomerPhone: order.RecipientPhone,
            CustomerAddress: order.Address.FullText,
            CustomerLocation: order.Address.Location,
            CustomerArea: customerArea,
            Note: order.Note,
            Lines: lines.Select(line => new OrderDispatchLine(LineId(order.Id, line.Key), line.Title, line.Qty,
                line.Options.Count == 0 ? null : string.Join(", ", line.Options.Select(option => option.Title)))).ToArray(),
            CashOrder: order.PayMethod == Order.Cash,
            DueToman: order.PayMethod == Order.Cash ? order.Total : 0,
            DeliveryFeeToman: order.DeliveryFee,
            Fulfillment: order.Fulfillment,
            CourierMode: order.CourierMode,
            CityId: order.Address.CityId,
            EstimatedReadyAt: order.AcceptedAt?.AddMinutes(order.PrepMinutes ?? 0),
            ReadyAt: order.ReadyAt, CourierCommissionRate: order.CourierCommissionRate, CourierRescueDiff: order.CourierRescueDiff);
    }

    /// <summary>A deterministic UUIDv5-like id from the order and the persisted line key.</summary>
    private static Guid LineId(Guid orderId, int lineKey)
    {
        Span<byte> input = stackalloc byte[20];
        _ = orderId.TryWriteBytes(input);
        BinaryPrimitives.WriteInt32BigEndian(input[16..], lineKey);
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(input, hash);
        Span<byte> bytes = hash[..16];
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x50);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }
}

using System.Text.Json.Serialization;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Ordering.Application.Checkout;
using Dokoon.Modules.Ordering.Domain.Orders;

namespace Dokoon.Modules.Ordering.Application.CustomerOrders;

/// <summary>The customer contract's Order: one shape for the detail, the list and the cancel reply.</summary>
public sealed record CustomerOrderDto
{
    public Guid Id { get; init; }
    public string Number { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public int Step { get; init; }
    public RestaurantCardDto Restaurant { get; init; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Fulfillment { get; init; }
    public string? CourierMode { get; init; }
    public string? FulfillmentType => Fulfillment?.ToUpperInvariant();
    public string? DeliveryProvider => OrderFulfillmentText.Provider(CourierMode);
    public CustomerOrderCourierDto? Courier { get; init; }
    public OrderDispatchSearch? Dispatch { get; init; }
    public IReadOnlyList<CustomerOrderLineDto> Lines { get; init; } = [];
    public CustomerOrderAddressDto? Address { get; init; } = new();
    public CustomerOrderRecipientDto Recipient { get; init; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Note { get; init; }
    public string PayMethod { get; init; } = Order.Cash;
    public string PaymentStatus { get; init; } = Order.CashDue;
    public CustomerOrderTotalsDto Totals { get; init; } = new();
    public int EtaMin { get; init; }
    public int EtaMax { get; init; }
    public DateTimeOffset PlacedAt { get; init; }
    public bool CanCancel { get; init; }
    public bool CanRate { get; init; }
}

public sealed record CustomerOrderLineDto(Guid FoodId, string Title, int Qty, long UnitPrice, long Total,
    IReadOnlyList<CustomerOrderOptionDto> Options);

public sealed record CustomerOrderOptionDto(Guid Id, string Title, long PriceDelta);

public sealed record CustomerOrderAddressDto
{
    public Guid Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string FullText { get; init; } = string.Empty;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Plaque { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Unit { get; init; }
    public CustomerOrderLocationDto Location { get; init; } = new();
    public string RecipientName { get; init; } = string.Empty;
    public string RecipientPhone { get; init; } = string.Empty;
}

public sealed record CustomerOrderLocationDto(double Lat = 0, double Lng = 0);

public sealed record CustomerOrderRecipientDto(string Mode = "self", string Name = "", string Phone = "");

public sealed record CustomerOrderTotalsDto(long Items = 0, long Fee = 0, long Discount = 0, long Total = 0);

public sealed record CustomerOrderPageDto(IReadOnlyList<CustomerOrderDto> Items, string? NextCursor);

/// <summary>What the cancel endpoint answers: the persisted change plus the derived buttons.</summary>
public sealed record CustomerOrderChangeDto(Guid Id, string Status, int Step, bool CanCancel);

public static class CustomerOrderMapping
{
    public static CustomerOrderDto ToDto(this Order order, RestaurantCardDto restaurant, OrderDispatchSearch? dispatch = null)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(restaurant);
        return new CustomerOrderDto
        {
            Id = order.Id,
            Number = order.Number,
            Status = order.Status.ToContract(),
            Step = order.Step,
            Restaurant = restaurant,
            Fulfillment = order.Fulfillment,
            CourierMode = order.CourierMode,
            Dispatch = order.Fulfillment == Order.Delivery && order.CourierMode == Order.CourierDokoon ? dispatch : null,
            Courier = order.CourierUserId is null
                ? null
                : new CustomerOrderCourierDto(order.CourierName ?? string.Empty, order.CourierPhone ?? string.Empty),
            Lines = order.Lines.Select(line => new CustomerOrderLineDto(line.FoodId, line.Title, line.Qty, line.UnitPrice,
                line.Total, line.Options.Select(option => new CustomerOrderOptionDto(option.Id, option.Title, option.PriceDelta)).ToArray()))
                .ToArray(),
            Address = order.Address is null || order.Fulfillment == Order.Pickup
                ? null
                : new CustomerOrderAddressDto
                {
                    Id = order.Address.Id,
                    Title = order.Address.Title,
                    FullText = order.Address.FullText,
                    Plaque = order.Address.Plate,
                    Unit = order.Address.Unit,
                    Location = new CustomerOrderLocationDto(order.Address.Location.Lat, order.Address.Location.Lng),
                    RecipientName = order.RecipientName,
                    RecipientPhone = order.RecipientPhone,
                },
            Recipient = new CustomerOrderRecipientDto(order.RecipientMode, order.RecipientName, order.RecipientPhone),
            Note = order.Note,
            PayMethod = order.PayMethod,
            PaymentStatus = order.PaymentStatus,
            Totals = new CustomerOrderTotalsDto(order.ItemsTotal, order.DeliveryFee, order.Discount, order.Total),
            EtaMin = order.EtaMin,
            EtaMax = order.EtaMax,
            PlacedAt = order.PlacedAt,
            CanCancel = order.Status == OrderStatus.Placed,
            CanRate = order.Status == OrderStatus.Delivered && order.RatedAt is null,
        };
    }

    public static CustomerOrderChangeDto ToDto(this CustomerOrderChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        return new CustomerOrderChangeDto(change.Id, change.Status.ToContract(), change.Step,
            CanCancel: change.Status == OrderStatus.Placed);
    }
}

public sealed record CustomerOrderCourierDto(string Name, string Phone);

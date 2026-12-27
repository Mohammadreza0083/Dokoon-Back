// TDD skeleton (E8)
using Dokoon.Modules.Ordering.Application.CustomerOrders;

namespace Dokoon.Modules.Ordering.Application.Checkout;

public sealed record OrderTotalsDto(long Items, long Fee, long Discount, long Total);

public sealed record PlacedOrderDto(Guid Id, string Number, string Status, int Step, string PayMethod, string PaymentStatus,
    OrderTotalsDto Totals, int EtaMin, int EtaMax, DateTimeOffset PlacedAt, bool CanCancel, bool CanRate,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Fulfillment = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? CourierMode = null)
{
    public string? FulfillmentType => Fulfillment?.ToUpperInvariant();
    public string? DeliveryProvider => OrderFulfillmentText.Provider(CourierMode);
}

public sealed record CreateOrderResultDto(PlacedOrderDto Order, PaymentInitDto? Payment = null);

public static class OrderDtoMapping
{
    public static PlacedOrderDto ToDto(this PlacedOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return new PlacedOrderDto(order.Id, order.Number, order.Status, order.Step, order.PayMethod, order.PaymentStatus,
            new OrderTotalsDto(order.ItemsTotal, order.DeliveryFee, order.Discount, order.Total),
            order.EtaMin, order.EtaMax, order.PlacedAt,
            CanCancel: order.Status == "PLACED", CanRate: false, order.Fulfillment, order.CourierMode);
    }
}

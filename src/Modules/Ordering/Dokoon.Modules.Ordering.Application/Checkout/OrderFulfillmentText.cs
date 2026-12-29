using Dokoon.Modules.Ordering.Domain.Orders;

namespace Dokoon.Modules.Ordering.Application.Checkout;

public sealed record ProviderChangeDto(string From, string To, DateTimeOffset At, string Reason)
{
    public static ProviderChangeDto? FromOrder(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return order.CourierChangedAt is { } at
            ? new ProviderChangeDto("RESTAURANT", "LOGHMECHI", at, Order.CourierRescueReason) : null;
    }
}

internal static class OrderFulfillmentText
{
    public static string? Provider(string? courier) => courier switch
    {
        Order.CourierOwn => "RESTAURANT",
        Order.CourierLoghmechi => "LOGHMECHI",
        _ => null,
    };
}

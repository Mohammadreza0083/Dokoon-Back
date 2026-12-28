using Dokoon.Modules.Ordering.Domain.Orders;

namespace Dokoon.Modules.Ordering.Application.Checkout;

internal static class OrderFulfillmentText
{
    public static string? Provider(string? courier) => courier switch
    {
        Order.CourierOwn => "RESTAURANT",
        Order.CourierDokoon => "DOKOON",
        _ => null,
    };
}

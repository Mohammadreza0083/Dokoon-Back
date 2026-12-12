using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Contracts;

public sealed record OrderDispatchLine(Guid LineId, string Name, int Qty, string? OptionsText);

public sealed record OrderDispatchInfo(Guid OrderId, string Number, string Status, Guid RestaurantId, string RestaurantName,
    string RestaurantAddress, string RestaurantPhone, GeoPoint RestaurantLocation, string RestaurantArea,
    string CustomerName, string CustomerPhone, string CustomerAddress, GeoPoint CustomerLocation, string CustomerArea,
    string? Note, IReadOnlyList<OrderDispatchLine> Lines, bool CashOrder, long DueToman, long DeliveryFeeToman,
    string Fulfillment = "delivery", string? CourierMode = null);

public interface IOrderDispatchInfo
{
    Task<OrderDispatchInfo?> GetAsync(Guid orderId, CancellationToken ct);
}

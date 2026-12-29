using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Contracts;

public sealed record OrderDispatchLine(Guid LineId, string Name, int Qty, string? OptionsText);

public sealed record OrderDispatchInfo(Guid OrderId, string Number, string Status, Guid RestaurantId, string RestaurantName,
    string RestaurantAddress, string RestaurantPhone, GeoPoint RestaurantLocation, string RestaurantArea,
    string CustomerName, string CustomerPhone, string CustomerAddress, GeoPoint CustomerLocation, string CustomerArea,
    string? Note, IReadOnlyList<OrderDispatchLine> Lines, bool CashOrder, long DueToman, long DeliveryFeeToman,
    string Fulfillment = "delivery", string? CourierMode = null, Guid? CityId = null,
    DateTimeOffset? EstimatedReadyAt = null, DateTimeOffset? ReadyAt = null, decimal? CourierCommissionRate = null, long CourierRescueDiff = 0);

public interface IOrderDispatchInfo
{
    Task<OrderDispatchInfo?> GetAsync(Guid orderId, CancellationToken ct);
}

/// <summary>Checks the delivery city recorded on the order, including orders dispatched before statement freezing.</summary>
public interface IOrderDispatchCityLookup
{
    Task<IReadOnlyList<Guid>> OrderIdsInCityAsync(IReadOnlyCollection<Guid> orderIds, Guid cityId, CancellationToken ct);
}

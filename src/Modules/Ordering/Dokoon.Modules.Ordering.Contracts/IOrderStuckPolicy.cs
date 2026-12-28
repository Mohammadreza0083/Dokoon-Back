namespace Dokoon.Modules.Ordering.Contracts;

public sealed record OrderStuckLimits(int PaymentUnknownMin, int RestaurantMin, int CourierMin, int CustomerMin);

/// <summary>Global thresholds for admin order monitoring.</summary>
public interface IOrderStuckPolicy
{
    Task<OrderStuckLimits> ReadAsync(CancellationToken ct);
}

namespace Dokoon.Modules.Ordering.Contracts;

/// <summary>Finance determines whether recorded restaurant debt rules out accepting cash.</summary>
public interface IRestaurantCashDebtGate
{
    Task<bool> BlocksCashAsync(Guid restaurantId, long? capOverride, CancellationToken ct);
}

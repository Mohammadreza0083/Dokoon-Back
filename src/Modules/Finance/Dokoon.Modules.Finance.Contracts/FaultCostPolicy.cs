namespace Dokoon.Modules.Finance.Contracts;

/// <summary>
/// The cancel fee charged to a restaurant for an order it lost by its own fault (D-251), as a percent of the whole
/// order. Null means that the restaurant's own commission rate applies.
/// </summary>
public sealed record FaultCostPolicy(decimal? FaultCancelFeePercent)
{
    public decimal PercentFor(decimal restaurantCommissionRate) => FaultCancelFeePercent ?? restaurantCommissionRate;
}

public interface IFaultCostPolicy
{
    Task<FaultCostPolicy> ReadAsync(CancellationToken ct);
}

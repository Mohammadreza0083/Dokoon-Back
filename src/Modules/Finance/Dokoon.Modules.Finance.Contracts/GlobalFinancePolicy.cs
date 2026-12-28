namespace Dokoon.Modules.Finance.Contracts;

/// <summary>The Dokoon courier fee up to a distance; the last tier has no upper distance.</summary>
public sealed record CourierFeeTier(double? UpToKm, long Fee)
{
    /// <summary>The fee of the first tier that covers the distance, or null while no tiers are configured.</summary>
    public static long? FeeAt(IReadOnlyList<CourierFeeTier>? tiers, double distanceKm)
        => tiers?.FirstOrDefault(tier => tier.UpToKm is null || distanceKm <= tier.UpToKm)?.Fee;
}

/// <summary>Upper bounds for the fee and radius that a restaurant sets for its own courier.</summary>
public sealed record OwnCourierLimits(long MaxFee, double MaxRadiusKm);

/// <summary>The saved platform-wide finance values. Orders keep the values that applied when they were placed.</summary>
public sealed record GlobalFinancePolicy(decimal DefaultCommissionRate, long? DefaultDebtCap, int DebtWarnPercent,
    OwnCourierLimits? OwnCourierLimits, IReadOnlyList<CourierFeeTier> CourierFeeTiers, decimal CourierCommissionRate = GlobalFinancePolicy.DefaultCourierCommissionRate)
{
    /// <summary>Owner decision 1: 12 percent of the delivery fee until an administrator saves another rate.</summary>
    public const decimal DefaultCourierCommissionRate = 12m;
}

public interface IGlobalFinancePolicy
{
    Task<GlobalFinancePolicy> ReadAsync(CancellationToken ct);
}

namespace Dokoon.SharedKernel;

/// <summary>One per-order rounding rule, pending the owner's exact-decimal decision.</summary>
public static class FinanceCommission
{
    public static bool ValidRate(decimal rate) => rate is >= 0 and <= 100 && decimal.Round(rate, 2) == rate;

    public static long Amount(long value, decimal rate) => (long)decimal.Floor(value * rate / 100m);

    public static long Restaurant(long items, long fee, decimal restaurantRate, decimal? courierRate)
        => Amount(courierRate is null ? checked(items + fee) : items, restaurantRate);

    public static long OwnCourier(long fee, bool loghmechiCourier, decimal? courierRate)
        => !loghmechiCourier && courierRate is { } rate ? Amount(fee, rate) : 0;
}

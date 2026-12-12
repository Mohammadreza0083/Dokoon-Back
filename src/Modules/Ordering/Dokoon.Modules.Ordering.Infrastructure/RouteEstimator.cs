using Dokoon.Modules.Ordering.Application.Abstractions;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Infrastructure;

/// <summary>
/// Straight-line distance with a road factor, driven at an urban average speed. A placeholder until a
/// map adapter replaces it; the numbers are a policy decision, not a measurement.
/// </summary>
public sealed class RouteEstimator : IRouteEstimator
{
    public const double RoadFactor = 1.3;
    public const double AverageSpeedKmh = 25;
    public const int MinimumMinutes = 5;

    public int EstimateMinutes(GeoPoint from, GeoPoint to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        var minutes = Math.Ceiling(from.DistanceKmTo(to) * RoadFactor / AverageSpeedKmh * 60);
        return Math.Max(MinimumMinutes, (int)minutes);
    }
}

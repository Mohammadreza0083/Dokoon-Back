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
    private const double EarthRadiusKm = 6371;

    public int EstimateMinutes(GeoPoint from, GeoPoint to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        var minutes = Math.Ceiling(StraightLineKm(from, to) * RoadFactor / AverageSpeedKmh * 60);
        return Math.Max(MinimumMinutes, (int)minutes);
    }

    private static double StraightLineKm(GeoPoint from, GeoPoint to)
    {
        var dLat = Degrees(to.Lat - from.Lat);
        var dLng = Degrees(to.Lng - from.Lng);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                + Math.Cos(Degrees(from.Lat)) * Math.Cos(Degrees(to.Lat)) * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return EarthRadiusKm * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    private static double Degrees(double value) => value * Math.PI / 180;
}

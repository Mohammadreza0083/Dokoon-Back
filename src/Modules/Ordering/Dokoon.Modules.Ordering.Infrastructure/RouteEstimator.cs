using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Ordering.Application.Abstractions;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Infrastructure;

/// <summary>
/// Road distance from the map at a fixed 20 km/h (owner decision 15). When the map is off, slow or finds no
/// route, the straight line with a road factor stands in, so accepting an order never depends on the provider.
/// </summary>
public sealed class RouteEstimator(IRouteMatrix map) : IRouteEstimator
{
    public const double RoadFactor = 1.3;
    public const double AverageSpeedKmh = 20;
    public const int MinimumMinutes = 5;
    public static readonly TimeSpan MapTimeout = TimeSpan.FromSeconds(2);

    public async Task<int> EstimateMinutesAsync(GeoPoint from, GeoPoint to, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        var km = await RoadKmAsync(from, to, ct) ?? from.DistanceKmTo(to) * RoadFactor;
        return Math.Max(MinimumMinutes, (int)Math.Ceiling(km / AverageSpeedKmh * 60));
    }

    private async Task<double?> RoadKmAsync(GeoPoint from, GeoPoint to, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(MapTimeout);
        try
        {
            var routes = await map.MatrixAsync([from], [to], TravelMode.Motorcycle, limit.Token);
            return routes.IsSuccess && routes.Value[0][0] is { } leg ? leg.DistanceMeters / 1000d : null;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }
}

using Dokoon.Modules.Ordering.Infrastructure;

namespace Dokoon.Modules.Ordering.Tests.Infrastructure;

public sealed class RouteEstimatorTests
{
    [Theory]
    [InlineData(0, 5)]
    [InlineData(0.001, 5)]
    [InlineData(0.05, 18)]
    [InlineData(0.1, 35)]
    public void Estimates_route_minutes_with_floor_and_rounding(double latitudeDelta, int expected)
    {
        var from = GeoPoint.Create(35, 51).Value;
        var to = GeoPoint.Create(35 + latitudeDelta, 51).Value;

        new RouteEstimator().EstimateMinutes(from, to).ShouldBe(expected);
    }
}

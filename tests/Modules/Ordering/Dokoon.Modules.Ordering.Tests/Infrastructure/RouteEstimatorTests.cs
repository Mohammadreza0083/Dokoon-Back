using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Ordering.Infrastructure;

namespace Dokoon.Modules.Ordering.Tests.Infrastructure;

public sealed class RouteEstimatorTests
{
    private static readonly GeoPoint From = GeoPoint.Create(35, 51).Value;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly IRouteMatrix _map = Substitute.For<IRouteMatrix>();

    [Theory]
    [InlineData(0, 5)]
    [InlineData(0.001, 5)]
    [InlineData(0.05, 22)]
    [InlineData(0.1, 44)]
    public async Task Without_a_map_the_straight_line_and_road_factor_are_used(double latitudeDelta, int expected)
    {
        MapAnswers(MapErrors.Unavailable);

        (await new RouteEstimator(_map).EstimateMinutesAsync(From, To(latitudeDelta), Ct)).ShouldBe(expected);
    }

    [Theory]
    [InlineData(10_000, 30)]
    [InlineData(10_001, 31)]
    [InlineData(100, 5)]
    public async Task The_road_distance_is_driven_at_20_kmh_whatever_the_map_duration_says(int meters, int expected)
    {
        MapAnswers(Legs(new RouteLeg(meters, 1)));

        (await new RouteEstimator(_map).EstimateMinutesAsync(From, To(0.05), Ct)).ShouldBe(expected);
    }

    [Fact]
    public async Task A_missing_route_falls_back_to_the_straight_line()
    {
        MapAnswers(Legs(null));

        (await new RouteEstimator(_map).EstimateMinutesAsync(From, To(0.05), Ct)).ShouldBe(22);
    }

    [Fact]
    public async Task A_map_that_never_answers_does_not_hold_the_order()
    {
        _map.MatrixAsync(default!, default!, default, default).ReturnsForAnyArgs(async call =>
        {
            await Task.Delay(Timeout.Infinite, call.Arg<CancellationToken>());
            return Legs(null);
        });

        (await new RouteEstimator(_map).EstimateMinutesAsync(From, To(0.05), Ct)).ShouldBe(22);
    }

    private static GeoPoint To(double latitudeDelta) => GeoPoint.Create(35 + latitudeDelta, 51).Value;

    private static Result<IReadOnlyList<IReadOnlyList<RouteLeg?>>> Legs(RouteLeg? leg)
        => Result<IReadOnlyList<IReadOnlyList<RouteLeg?>>>.Success([[leg]]);

    private void MapAnswers(Result<IReadOnlyList<IReadOnlyList<RouteLeg?>>> answer)
        => _map.MatrixAsync(default!, default!, default, default).ReturnsForAnyArgs(answer);
}

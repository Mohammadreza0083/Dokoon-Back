using Dokoon.Modules.Geo.Application.Abstractions;
using Dokoon.Modules.Geo.Application.CheckZone;
using Dokoon.Modules.Geo.Application.GetCities;

namespace Dokoon.Modules.Geo.Tests.Application;

public sealed class GetCitiesQueryHandlerTests
{
    private readonly IGeoReadStore _store = Substitute.For<IGeoReadStore>();

    [Fact]
    public async Task Cities_are_returned_in_the_store_order_with_their_center()
    {
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        _store.ListActiveCitiesAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new CityView(first, "Tehran", 35.6892, 51.389),
            new CityView(second, "Karaj", 35.84, 50.94),
        ]);

        var result = await new GetCitiesQueryHandler(_store).Handle(new GetCitiesQuery(), CancellationToken.None);

        result.Value.ShouldBe(
        [
            new CityDto(first.ToString(), "Tehran", new LatLngDto(35.6892, 51.389)),
            new CityDto(second.ToString(), "Karaj", new LatLngDto(35.84, 50.94)),
        ]);
    }

    [Fact]
    public async Task No_city_is_an_empty_list_not_an_error()
    {
        _store.ListActiveCitiesAsync(Arg.Any<CancellationToken>()).Returns([]);

        var result = await new GetCitiesQueryHandler(_store).Handle(new GetCitiesQuery(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeEmpty();
    }
}

public sealed class CheckZoneQueryHandlerTests
{
    private readonly IGeoReadStore _store = Substitute.For<IGeoReadStore>();

    private ValueTask<Result<ZoneCheckDto>> Check(double lat, double lng)
        => new CheckZoneQueryHandler(_store).Handle(new CheckZoneQuery(lat, lng), CancellationToken.None);

    [Fact]
    public async Task A_point_in_a_zone_answers_with_its_city()
    {
        var city = Guid.CreateVersion7();
        _store.FindCityAtAsync(Arg.Is<GeoPoint>(p => p.Lat == 35.7 && p.Lng == 51.4), Arg.Any<CancellationToken>()).Returns(city);

        (await Check(35.7, 51.4)).Value.ShouldBe(new ZoneCheckDto(true, city.ToString()));
    }

    [Fact]
    public async Task A_point_outside_every_zone_is_not_an_error()
    {
        _store.FindCityAtAsync(Arg.Any<GeoPoint>(), Arg.Any<CancellationToken>()).Returns((Guid?)null);

        (await Check(29.6, 52.5)).Value.ShouldBe(new ZoneCheckDto(false, null));
    }

    [Fact]
    public async Task An_impossible_point_never_reaches_the_store()
    {
        (await Check(91, 0)).Error.ShouldBe(GeoPoint.Invalid);
        await _store.DidNotReceiveWithAnyArgs().FindCityAtAsync(default!, default);
    }
}

public sealed class CheckZoneQueryValidatorTests
{
    private static readonly CheckZoneQueryValidator Validator = new();

    [Theory]
    [InlineData(35.7, 51.4)]
    [InlineData(-90, 180)]
    public void Points_in_range_are_valid(double lat, double lng)
        => Validator.Validate(new CheckZoneQuery(lat, lng)).IsValid.ShouldBeTrue();

    [Theory]
    [InlineData(90.5, 51.4)]
    [InlineData(-91, 51.4)]
    [InlineData(35.7, 181)]
    [InlineData(35.7, -180.5)]
    [InlineData(double.NaN, 51.4)]
    public void Points_out_of_range_are_rejected(double lat, double lng)
        => Validator.Validate(new CheckZoneQuery(lat, lng)).IsValid.ShouldBeFalse();
}

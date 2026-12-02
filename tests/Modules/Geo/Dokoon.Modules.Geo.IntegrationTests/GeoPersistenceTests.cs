using Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;
using Dokoon.Modules.Geo.Domain.Cities;
using Dokoon.Modules.Geo.Domain.Zones;
using Dokoon.Modules.Geo.Infrastructure;
using Dokoon.Modules.Geo.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Dokoon.Modules.Geo.IntegrationTests;

/// <summary>Real PostGIS through the DML-only role. Every test works in its own area so they never overlap.</summary>
[Collection(nameof(PostgresCollection))]
public sealed class GeoPersistenceTests(PostgresFixture db) : IAsyncLifetime
{
    private static readonly GeometryFactory Factory = new(new PrecisionModel(), 4326);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await using var owner = GeoDbContext.Create(db.Owner);
        await owner.Database.MigrateAsync(Ct);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static MultiPolygon Box(double lng1, double lat1, double lng2, double lat2)
    {
        var ring = Factory.CreateLinearRing(
        [
            new Coordinate(lng1, lat1), new Coordinate(lng2, lat1), new Coordinate(lng2, lat2),
            new Coordinate(lng1, lat2), new Coordinate(lng1, lat1),
        ]);
        return Factory.CreateMultiPolygon([Factory.CreatePolygon(ring)]);
    }

    private static GeoPoint At(double lat, double lng) => GeoPoint.Create(lat, lng).Value;

    /// <summary>A fresh area far from the others, so parallel tests and old rows never interfere.</summary>
    private static (double Lng, double Lat) FreeArea()
        => (-170 + Random.Shared.Next(0, 300) + Random.Shared.NextDouble() * 0.5, -60 + Random.Shared.Next(0, 110) + Random.Shared.NextDouble() * 0.5);

    private async Task<City> SaveCityAsync(string name, int sortOrder, params MultiPolygon[] zones)
    {
        await using var context = GeoDbContext.Create(db.App);
        var center = zones.Length > 0 ? zones[0].Centroid : Factory.CreatePoint(new Coordinate(0, 0));
        var city = City.Create(name, At(center.Y, center.X), sortOrder);
        context.Cities.Add(city);
        foreach (var area in zones)
        {
            context.Zones.Add(ServiceZone.Create(city.Id, name + " zone", area));
        }

        await context.SaveChangesAsync(Ct);
        return city;
    }

    private static GeoReadStore Store(GeoDbContext context) => new(context);

    [Fact]
    public async Task A_point_inside_the_zone_is_found_with_lat_lng_in_the_right_order()
    {
        // A tall, thin zone: swapping lat and lng puts the test point far outside it.
        var (lng, lat) = FreeArea();
        var city = await SaveCityAsync("Tall", 1, Box(lng, lat, lng + 0.01, lat + 0.4));

        await using var context = GeoDbContext.Create(db.App);
        (await Store(context).FindCityAtAsync(At(lat + 0.2, lng + 0.005), Ct)).ShouldBe(city.Id);
    }

    [Fact]
    public async Task A_point_outside_every_zone_finds_nothing()
    {
        var (lng, lat) = FreeArea();
        await SaveCityAsync("Small", 1, Box(lng, lat, lng + 0.1, lat + 0.1));

        await using var context = GeoDbContext.Create(db.App);
        (await Store(context).FindCityAtAsync(At(lat + 0.3, lng + 0.3), Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task A_point_on_the_border_is_inside()
    {
        var (lng, lat) = FreeArea();
        var city = await SaveCityAsync("Border", 1, Box(lng, lat, lng + 0.1, lat + 0.1));

        await using var context = GeoDbContext.Create(db.App);
        (await Store(context).FindCityAtAsync(At(lat, lng + 0.05), Ct)).ShouldBe(city.Id);
    }

    [Fact]
    public async Task An_inactive_zone_or_an_inactive_city_is_ignored()
    {
        var (lng, lat) = FreeArea();
        var city = await SaveCityAsync("Paused", 1, Box(lng, lat, lng + 0.1, lat + 0.1));
        var point = At(lat + 0.05, lng + 0.05);

        await using (var context = GeoDbContext.Create(db.App))
        {
            (await context.Cities.SingleAsync(c => c.Id == city.Id, Ct)).Deactivate();
            await context.SaveChangesAsync(Ct);
        }

        await using (var context = GeoDbContext.Create(db.App))
        {
            (await Store(context).FindCityAtAsync(point, Ct)).ShouldBeNull();
            (await Store(context).ListActiveCitiesAsync(Ct)).ShouldNotContain(c => c.Id == city.Id);
        }

        var (lng2, lat2) = FreeArea();
        var other = await SaveCityAsync("ZoneOff", 1, Box(lng2, lat2, lng2 + 0.1, lat2 + 0.1));
        await using (var context = GeoDbContext.Create(db.App))
        {
            (await context.Zones.SingleAsync(z => z.CityId == other.Id, Ct)).Deactivate();
            await context.SaveChangesAsync(Ct);
        }

        await using (var context = GeoDbContext.Create(db.App))
        {
            (await Store(context).FindCityAtAsync(At(lat2 + 0.05, lng2 + 0.05), Ct)).ShouldBeNull();
        }
    }

    [Fact]
    public async Task Overlapping_zones_answer_with_the_city_of_the_lowest_sort_order()
    {
        var (lng, lat) = FreeArea();
        var area = Box(lng, lat, lng + 0.1, lat + 0.1);
        await SaveCityAsync("Second", 5, area);
        var first = await SaveCityAsync("First", 2, area);

        await using var context = GeoDbContext.Create(db.App);
        (await Store(context).FindCityAtAsync(At(lat + 0.05, lng + 0.05), Ct)).ShouldBe(first.Id);
    }

    [Fact]
    public async Task Active_cities_are_listed_by_sort_order_then_name()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        await SaveCityAsync("b-" + suffix, -1000);
        await SaveCityAsync("a-" + suffix, -1000);
        await SaveCityAsync("c-" + suffix, -2000);

        await using var context = GeoDbContext.Create(db.App);
        var mine = (await Store(context).ListActiveCitiesAsync(Ct)).Where(c => c.Name.EndsWith(suffix, StringComparison.Ordinal)).Select(c => c.Name);

        mine.ShouldBe(["c-" + suffix, "a-" + suffix, "b-" + suffix]);
    }

    [Fact]
    public async Task The_center_round_trips_as_lat_lng()
    {
        await using (var context = GeoDbContext.Create(db.App))
        {
            context.Cities.Add(City.Create("RoundTrip", At(35.6892, 51.389), -5000));
            await context.SaveChangesAsync(Ct);
        }

        await using var read = GeoDbContext.Create(db.App);
        var view = (await Store(read).ListActiveCitiesAsync(Ct)).First(c => c.Name == "RoundTrip");
        view.Lat.ShouldBe(35.6892, 1e-9);
        view.Lng.ShouldBe(51.389, 1e-9);
    }

    [Fact]
    public async Task The_service_area_query_for_other_modules_answers_like_the_store()
    {
        var (lng, lat) = FreeArea();
        var city = await SaveCityAsync("Public", 1, Box(lng, lat, lng + 0.1, lat + 0.1));

        await using var context = GeoDbContext.Create(db.App);
        Dokoon.Modules.Geo.Contracts.IServiceAreaQuery query = Store(context);
        (await query.CityAtAsync(At(lat + 0.05, lng + 0.05), Ct)).ShouldBe(city.Id);
    }
}

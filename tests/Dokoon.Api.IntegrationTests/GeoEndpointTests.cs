using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Modules.Geo.Domain.Cities;
using Dokoon.Modules.Geo.Domain.Zones;
using Dokoon.Modules.Geo.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using NetTopologySuite.Geometries;

namespace Dokoon.Api.IntegrationTests;

/// <summary>B-16: GET /cities and GET /geo/zone-check over HTTP.</summary>
public sealed class GeoEndpointTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static readonly GeometryFactory Factory = new(new PrecisionModel(), 4326);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<City> SeedCityAsync(double lng, double lat, int sortOrder = 1)
    {
        var ring = Factory.CreateLinearRing(
        [
            new Coordinate(lng, lat), new Coordinate(lng + 0.1, lat), new Coordinate(lng + 0.1, lat + 0.1),
            new Coordinate(lng, lat + 0.1), new Coordinate(lng, lat),
        ]);
        await using var context = GeoDbContext.Create(fx.AppConnection);
        var city = City.Create("City-" + Guid.NewGuid().ToString("N")[..6], GeoPoint.Create(lat + 0.05, lng + 0.05).Value, sortOrder);
        context.Cities.Add(city);
        context.Zones.Add(ServiceZone.Create(city.Id, "Zone", Factory.CreateMultiPolygon([Factory.CreatePolygon(ring)])));
        await context.SaveChangesAsync(Ct);
        return city;
    }

    private static string ZoneCheck(double lat, double lng)
        => string.Create(CultureInfo.InvariantCulture, $"/v1/geo/zone-check?lat={lat}&lng={lng}");

    [Fact]
    public async Task Cities_are_public_and_carry_their_center()
    {
        var city = await SeedCityAsync(40.0, 20.0);

        var res = await fx.Api.Client().GetAsync("/v1/cities", Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>(Ct);
        body.ValueKind.ShouldBe(JsonValueKind.Array);
        var mine = body.EnumerateArray().Single(c => c.GetProperty("id").GetString() == city.Id.ToString());
        mine.GetProperty("name").GetString().ShouldBe(city.Name);
        mine.GetProperty("center").GetProperty("lat").GetDouble().ShouldBe(20.05, 1e-9);
        mine.GetProperty("center").GetProperty("lng").GetDouble().ShouldBe(40.05, 1e-9);
    }

    [Fact]
    public async Task Zone_check_needs_a_signed_in_caller()
    {
        var res = await fx.Api.Client().GetAsync(ZoneCheck(35.7, 51.4), Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Zone_check_answers_in_zone_with_the_city()
    {
        var city = await SeedCityAsync(41.0, 21.0);
        var c = await fx.SignedInAsync();

        var res = await c.GetAsync(ZoneCheck(21.05, 41.05), Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>(Ct);
        body.GetProperty("inZone").GetBoolean().ShouldBeTrue();
        body.GetProperty("cityId").GetString().ShouldBe(city.Id.ToString());
    }

    [Fact]
    public async Task Zone_check_outside_answers_false_without_a_city()
    {
        var c = await fx.SignedInAsync();

        var body = await (await c.GetAsync(ZoneCheck(-45.5, -100.5), Ct)).Content.ReadFromJsonAsync<JsonElement>(Ct);

        body.GetProperty("inZone").GetBoolean().ShouldBeFalse();
        (!body.TryGetProperty("cityId", out var id) || id.ValueKind == JsonValueKind.Null).ShouldBeTrue();
    }

    [Theory]
    [InlineData("/v1/geo/zone-check?lat=95&lng=51")]
    [InlineData("/v1/geo/zone-check?lat=35&lng=-200")]
    public async Task Impossible_coordinates_are_422(string path)
    {
        var c = await fx.SignedInAsync();

        var res = await c.GetAsync(path, Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await res.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString().ShouldBe("VALIDATION_FAILED");
    }

    [Theory]
    [InlineData("/v1/geo/zone-check?lat=abc&lng=51")]
    [InlineData("/v1/geo/zone-check?lng=51")]
    public async Task Missing_or_malformed_coordinates_are_400(string path)
    {
        var c = await fx.SignedInAsync();

        (await c.GetAsync(path, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Both_routes_are_documented()
    {
        var doc = await fx.Api.Client().GetFromJsonAsync<JsonElement>("/openapi/v1.json", Ct);

        foreach (var path in new[] { "/cities", "/geo/zone-check" })
        {
            var get = doc.GetProperty("paths").GetProperty(path).GetProperty("get");
            get.GetProperty("summary").GetString().ShouldNotBeNullOrWhiteSpace();
            get.GetProperty("responses").TryGetProperty("200", out _).ShouldBeTrue();
        }

        doc.GetProperty("paths").GetProperty("/geo/zone-check").GetProperty("get").GetProperty("responses").TryGetProperty("422", out _).ShouldBeTrue();
    }
}

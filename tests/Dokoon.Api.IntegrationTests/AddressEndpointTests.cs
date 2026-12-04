using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Modules.Geo.Domain.Cities;
using Dokoon.Modules.Geo.Domain.Zones;
using Dokoon.Modules.Geo.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Dokoon.Api.IntegrationTests;

/// <summary>E3 T3 (B-20): /addresses end to end, with a real service zone.</summary>
public sealed class AddressEndpointTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static readonly GeometryFactory Factory = new(new PrecisionModel(), 4326);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A 0.1 degree square zone in a free area; returns its south-west corner (lat, lng).</summary>
    private async Task<(double Lat, double Lng, Guid ZoneId)> SeedZoneAsync()
    {
        var lng = -150 + Random.Shared.Next(0, 280) + Random.Shared.NextDouble() * 0.5;
        var lat = -50 + Random.Shared.Next(0, 90) + Random.Shared.NextDouble() * 0.5;
        var ring = Factory.CreateLinearRing(
        [
            new Coordinate(lng, lat), new Coordinate(lng + 0.1, lat), new Coordinate(lng + 0.1, lat + 0.1),
            new Coordinate(lng, lat + 0.1), new Coordinate(lng, lat),
        ]);
        await using var context = GeoDbContext.Create(fx.AppConnection);
        var city = City.Create("Addr-" + Ids.New().ToString("N")[..6], GeoPoint.Create(lat + 0.05, lng + 0.05).Value, 5);
        var zone = ServiceZone.Create(city.Id, "Zone", Factory.CreateMultiPolygon([Factory.CreatePolygon(ring)]));
        context.Cities.Add(city);
        context.Zones.Add(zone);
        await context.SaveChangesAsync(Ct);
        return (lat, lng, zone.Id);
    }

    private static object Body(double lat, double lng, string phone = "09121234567", string title = "Home")
        => new { title, fullText = "Main street 1", location = new { lat, lng }, recipientName = "Sara", recipientPhone = phone };

    private static async Task<JsonElement> Json(HttpResponseMessage res) => await res.Content.ReadFromJsonAsync<JsonElement>(Ct);

    [Fact]
    public async Task Addresses_need_a_customer_session()
    {
        (await fx.Api.Client().GetAsync("/v1/addresses", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await (await fx.SignedInAsync("restaurant")).GetAsync("/v1/addresses", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task An_address_inside_the_zone_is_created_with_lat_and_lng_in_order()
    {
        var (lat, lng, _) = await SeedZoneAsync();
        var c = await fx.SignedInAsync();

        var res = await c.PostAsJsonAsync("/v1/addresses", Body(lat + 0.03, lng + 0.07), Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await Json(res);
        body.GetProperty("location").GetProperty("lat").GetDouble().ShouldBe(lat + 0.03, 1e-9);
        body.GetProperty("location").GetProperty("lng").GetDouble().ShouldBe(lng + 0.07, 1e-9);
        body.GetProperty("inZone").GetBoolean().ShouldBeTrue();
        res.Headers.Location!.ToString().ShouldEndWith(body.GetProperty("id").GetString()!);
    }

    [Fact]
    public async Task A_point_on_the_zone_border_is_inside()
    {
        var (lat, lng, _) = await SeedZoneAsync();

        (await (await fx.SignedInAsync()).PostAsJsonAsync("/v1/addresses", Body(lat, lng + 0.05), Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task An_address_outside_every_zone_is_422_out_of_zone()
    {
        var res = await (await fx.SignedInAsync()).PostAsJsonAsync("/v1/addresses", Body(-89.5, 179.5), Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await Json(res)).GetProperty("code").GetString().ShouldBe("OUT_OF_ZONE");
    }

    [Fact]
    public async Task The_twenty_first_address_is_422_and_allowed_again_after_a_delete()
    {
        var (lat, lng, _) = await SeedZoneAsync();
        var c = await fx.SignedInAsync();
        string? first = null;
        for (var i = 0; i < 20; i++)
        {
            var created = await c.PostAsJsonAsync("/v1/addresses", Body(lat + 0.05, lng + 0.05, title: $"A{i}"), Ct);
            created.StatusCode.ShouldBe(HttpStatusCode.Created);
            first ??= (await Json(created)).GetProperty("id").GetString();
        }

        var over = await c.PostAsJsonAsync("/v1/addresses", Body(lat + 0.05, lng + 0.05), Ct);
        over.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await Json(over)).GetProperty("code").GetString().ShouldBe("ADDRESS_LIMIT_REACHED");

        (await c.DeleteAsync($"/v1/addresses/{first}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await c.PostAsJsonAsync("/v1/addresses", Body(lat + 0.05, lng + 0.05), Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Another_customers_address_is_404_for_patch_and_delete()
    {
        var (lat, lng, _) = await SeedZoneAsync();
        var owner = await fx.SignedInAsync();
        var id = (await Json(await owner.PostAsJsonAsync("/v1/addresses", Body(lat + 0.05, lng + 0.05), Ct))).GetProperty("id").GetString();
        var intruder = await fx.SignedInAsync();

        (await intruder.PatchAsJsonAsync($"/v1/addresses/{id}", Body(lat + 0.05, lng + 0.05, title: "Mine now"), Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await intruder.DeleteAsync($"/v1/addresses/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var list = await Json(await owner.GetAsync("/v1/addresses", Ct));
        list.GetProperty("items").EnumerateArray().Single().GetProperty("title").GetString().ShouldBe("Home");
    }

    [Fact]
    public async Task The_list_is_paged_with_a_cursor_and_limit()
    {
        var (lat, lng, _) = await SeedZoneAsync();
        var c = await fx.SignedInAsync();
        for (var i = 0; i < 7; i++)
        {
            (await c.PostAsJsonAsync("/v1/addresses", Body(lat + 0.05, lng + 0.05, title: $"A{i}"), Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        var first = await Json(await c.GetAsync("/v1/addresses?limit=5", Ct));
        first.GetProperty("items").GetArrayLength().ShouldBe(5);
        first.GetProperty("items")[0].GetProperty("title").GetString().ShouldBe("A6");
        var cursor = first.GetProperty("nextCursor").GetString();

        var second = await Json(await c.GetAsync($"/v1/addresses?limit=5&cursor={Uri.EscapeDataString(cursor!)}", Ct));
        second.GetProperty("items").GetArrayLength().ShouldBe(2);
        second.GetProperty("nextCursor").ValueKind.ShouldBe(JsonValueKind.Null);

        (await c.GetAsync("/v1/addresses?limit=51", Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await c.GetAsync("/v1/addresses?cursor=not-a-cursor", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task In_zone_turns_false_when_the_zone_is_switched_off()
    {
        var (lat, lng, zoneId) = await SeedZoneAsync();
        var c = await fx.SignedInAsync();
        (await c.PostAsJsonAsync("/v1/addresses", Body(lat + 0.05, lng + 0.05), Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);

        await using (var context = GeoDbContext.Create(fx.AppConnection))
        {
            (await context.Zones.SingleAsync(z => z.Id == zoneId, Ct)).Deactivate();
            await context.SaveChangesAsync(Ct);
        }

        var list = await Json(await c.GetAsync("/v1/addresses", Ct));
        list.GetProperty("items")[0].GetProperty("inZone").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Persian_digits_in_the_recipient_phone_are_normalized()
    {
        var (lat, lng, _) = await SeedZoneAsync();

        var res = await (await fx.SignedInAsync()).PostAsJsonAsync("/v1/addresses",
            Body(lat + 0.05, lng + 0.05, phone: "\u06F0\u06F9\u06F1\u06F2\u06F7\u06F6\u06F5\u06F4\u06F3\u06F2\u06F1"), Ct);

        (await Json(res)).GetProperty("recipientPhone").GetString().ShouldBe("09127654321");
    }

    [Fact]
    public async Task Addresses_and_phones_never_reach_the_logs()
    {
        var (lat, lng, _) = await SeedZoneAsync();
        var c = await fx.SignedInAsync();

        await c.PostAsJsonAsync("/v1/addresses", new
        {
            title = "Home",
            fullText = "Secret Lane 4242",
            location = new { lat = lat + 0.05, lng = lng + 0.05 },
            recipientName = "Sara",
            recipientPhone = "09129998877",
        }, Ct);

        var logs = string.Join(" | ", fx.Api.Logs.Rendered);
        logs.ShouldNotContain("Secret Lane 4242");
        logs.ShouldNotContain("09129998877");
    }
}

using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Dokoon.Api.IntegrationTests;

namespace Dokoon.ContractTests;

/// <summary>E3 T2 (B-19): /me, /me/settings and /me/invite match the customer contract.</summary>
public sealed class CustomersContractTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Me_matches_the_User_schema_before_and_after_a_patch()
    {
        var c = await fx.SignedInAsync();

        var before = JsonNode.Parse(await c.GetStringAsync("/v1/me", Ct))!;
        ContractDocument.Load("customer").Validate("User", before).IsValid.ShouldBeTrue(before.ToJsonString());

        var res = await c.PatchAsJsonAsync("/v1/me", new { name = "Contract" }, Ct);
        var after = JsonNode.Parse(await res.Content.ReadAsStringAsync(Ct))!;
        ContractDocument.Load("customer").Validate("User", after).IsValid.ShouldBeTrue(after.ToJsonString());
    }

    [Fact]
    public async Task Settings_match_the_Settings_schema()
    {
        var body = JsonNode.Parse(await (await fx.SignedInAsync()).GetStringAsync("/v1/me/settings", Ct))!;

        ContractDocument.Load("customer").Validate("Settings", body).IsValid.ShouldBeTrue(body.ToJsonString());
    }

    [Fact]
    public async Task Invite_has_the_inline_contract_shape()
    {
        var body = JsonNode.Parse(await (await fx.SignedInAsync()).GetStringAsync("/v1/me/invite", Ct))!.AsObject();

        body.Select(p => p.Key).Order().ShouldBe(["code", "link", "text"]);
        body.All(p => p.Value is JsonValue v && v.TryGetValue<string>(out _)).ShouldBeTrue();
    }
}

/// <summary>E3 T3 (B-20): each address item matches the customer contract's Address schema.</summary>
public sealed class AddressContractTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Created_and_listed_addresses_match_the_Address_schema()
    {
        await using (var context = Dokoon.Modules.Geo.Infrastructure.Persistence.GeoDbContext.Create(fx.AppConnection))
        {
            var factory = new NetTopologySuite.Geometries.GeometryFactory(new NetTopologySuite.Geometries.PrecisionModel(), 4326);
            var ring = factory.CreateLinearRing(
            [
                new(10, 10), new(10.1, 10), new(10.1, 10.1), new(10, 10.1), new(10, 10),
            ]);
            var city = Dokoon.Modules.Geo.Domain.Cities.City.Create("AddrContract", Dokoon.SharedKernel.GeoPoint.Create(10.05, 10.05).Value, 1);
            context.Cities.Add(city);
            context.Zones.Add(Dokoon.Modules.Geo.Domain.Zones.ServiceZone.Create(city.Id, "Z", factory.CreateMultiPolygon([factory.CreatePolygon(ring)])));
            await context.SaveChangesAsync(Ct);
        }

        var c = await fx.SignedInAsync();
        var res = await c.PostAsJsonAsync("/v1/addresses", new
        {
            title = "Home",
            fullText = "Main street 1",
            location = new { lat = 10.05, lng = 10.05 },
            recipientName = "Sara",
            recipientPhone = "09121234567",
        }, Ct);
        var created = JsonNode.Parse(await res.Content.ReadAsStringAsync(Ct))!;
        ContractDocument.Load("customer").Validate("Address", created).IsValid.ShouldBeTrue(created.ToJsonString());

        var page = JsonNode.Parse(await c.GetStringAsync("/v1/addresses", Ct))!;
        foreach (var item in page["items"]!.AsArray())
        {
            ContractDocument.Load("customer").Validate("Address", item!).IsValid.ShouldBeTrue(item!.ToJsonString());
        }
    }
}

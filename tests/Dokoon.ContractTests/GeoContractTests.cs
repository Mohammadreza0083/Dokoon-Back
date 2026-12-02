using System.Globalization;
using System.Text.Json.Nodes;
using Dokoon.Api.IntegrationTests;

namespace Dokoon.ContractTests;

/// <summary>B-16: /cities items match the customer contract's City schema.</summary>
public sealed class GeoContractTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_city_matches_the_City_schema()
    {
        await using (var context = Dokoon.Modules.Geo.Infrastructure.Persistence.GeoDbContext.Create(fx.AppConnection))
        {
            context.Cities.Add(Dokoon.Modules.Geo.Domain.Cities.City.Create("Contract", Dokoon.SharedKernel.GeoPoint.Create(35.7, 51.4).Value, 1));
            await context.SaveChangesAsync(Ct);
        }

        var body = JsonNode.Parse(await fx.Api.Client().GetStringAsync("/v1/cities", Ct))!.AsArray();

        body.Count.ShouldBeGreaterThan(0);
        foreach (var city in body)
        {
            ContractDocument.Load("customer").Validate("City", city!).IsValid.ShouldBeTrue(city!.ToJsonString());
        }
    }

    [Fact]
    public async Task Zone_check_returns_the_inline_contract_shape()
    {
        var c = await fx.SignedInAsync();

        var body = JsonNode.Parse(await c.GetStringAsync(string.Create(CultureInfo.InvariantCulture, $"/v1/geo/zone-check?lat={-45.5}&lng={-100.5}"), Ct))!;

        body["inZone"]!.GetValue<bool>().ShouldBeFalse();
    }
}

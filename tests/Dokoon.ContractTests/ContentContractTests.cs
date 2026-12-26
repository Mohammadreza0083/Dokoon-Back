using System.Text.Json.Nodes;
using Dokoon.Api.IntegrationTests;
using Dokoon.Modules.Content.Domain;
using Dokoon.Modules.Content.Infrastructure.Persistence;

namespace Dokoon.ContractTests;

/// <summary>B-17: AppConfig and the two DocType shapes against their contracts.</summary>
public sealed class ContentContractTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static void ShouldMatch(string contract, string schema, JsonNode body)
        => ContractDocument.Load(contract).Validate(schema, body).IsValid.ShouldBeTrue($"{contract}/{schema}: {body.ToJsonString()}");

    [Fact]
    public async Task App_config_matches_AppConfig()
        => ShouldMatch("customer", "AppConfig", JsonNode.Parse(await fx.Api.Client().GetStringAsync("/v1/app/config", Ct))!);

    [Fact]
    public async Task Guest_support_info_matches_the_pinned_customer_response()
    {
        using var client = fx.Api.Client();
        var body = JsonNode.Parse(await client.GetStringAsync("/v1/support/info", Ct))!;
        ContractDocument.Load("customer").ValidateResponse("/support/info", "get", "200", body).IsValid.ShouldBeTrue();
        var support = body.AsObject();
        support.ContainsKey("contacts").ShouldBeTrue();
        support.ContainsKey("faqs").ShouldBeTrue();
        support.ContainsKey("socials").ShouldBeTrue();
    }

    [Fact]
    public async Task Doc_types_match_each_contract()
    {
        await using (var context = ContentDbContext.Create(fx.AppConnection))
        {
            context.AddRange(
                DocType.Create(PartnerAudience.Restaurant, "License", "hint", true, ["image/jpeg"], 5, 1),
                DocType.Create(PartnerAudience.Courier, "Card", "front", true, ["image/png"], 5, 1));
            await context.SaveChangesAsync(Ct);
        }

        var restaurant = JsonNode.Parse(await (await fx.SignedInAsync("restaurant")).GetStringAsync("/v1/r/doc-types", Ct))!.AsArray();
        var courier = JsonNode.Parse(await (await fx.CourierSignedInAsync()).GetStringAsync("/v1/c/doc-types", Ct))!.AsArray();

        foreach (var item in restaurant) ShouldMatch("restaurant", "DocType", item!);
        foreach (var item in courier) ShouldMatch("courier", "DocType", item!);
    }
}

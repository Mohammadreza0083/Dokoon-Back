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

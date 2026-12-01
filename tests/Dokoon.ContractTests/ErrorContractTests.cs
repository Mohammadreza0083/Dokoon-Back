using System.Text.Json.Nodes;
using Dokoon.Api.Tests.Infrastructure;

namespace Dokoon.ContractTests;

public sealed class ErrorContractTests(DokoonApiFactory f) : IClassFixture<DokoonApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("customer")]
    [InlineData("restaurant")]
    [InlineData("courier")]
    public void Contract_files_are_present(string name) => Should.NotThrow(() => ContractDocument.Load(name));

    [Fact]
    public async Task Not_found_body_matches_customer_error_schema()
    {
        var res = await f.Https().GetAsync("/v1/does-not-exist", Ct);
        var body = JsonNode.Parse(await res.Content.ReadAsStringAsync(Ct))!;
        ContractDocument.Load("customer").Validate("Error", body).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Validator_rejects_a_body_missing_required_fields()
        => ContractDocument.Load("customer").Validate("Error", JsonNode.Parse("""{"message":"x"}""")!).IsValid.ShouldBeFalse();

    [Fact]
    public void Validator_resolves_component_refs()
    {
        var page = JsonNode.Parse("""{"items":[{"bogus":1}],"nextCursor":null}""")!;
        Should.NotThrow(() => ContractDocument.Load("customer").Validate("RestaurantPage", page));
    }
}

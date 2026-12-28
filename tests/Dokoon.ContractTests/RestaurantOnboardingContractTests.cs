using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Dokoon.Api.IntegrationTests;
using Dokoon.Api.IntegrationTests.Catalog;
using Dokoon.Api.IntegrationTests.Onboarding;
using Dokoon.Modules.Content.Domain;

namespace Dokoon.ContractTests;

public sealed class RestaurantOnboardingContractTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Registration_returns_the_inline_pending_response()
    {
        var city = await new CatalogTestData(fx).CityAsync(Ct);
        await new OnboardingTestData(fx).PublishFixtureTermsAsync(Ct);
        using var client = await fx.SignedInAsync("restaurant");
        using var response = await client.PostAsJsonAsync("/v1/r/registration", OnboardingTestData.Registration(city.Center.Lat, city.Center.Lng), Ct);
        var body = await OnboardingTestData.JsonAsync(response, HttpStatusCode.Created, Ct);
        body.GetProperty("status").GetString().ShouldBe("pending");
    }

    [Fact]
    public async Task New_status_matches_the_status_schema_with_the_planned_enum_extension()
    {
        using var client = await fx.SignedInAsync("restaurant");
        var body = JsonNode.Parse(await client.GetStringAsync("/v1/r/registration/status", Ct))!.AsObject();
        body["status"]!.GetValue<string>().ShouldBe("new");
        body["status"] = "pending";

        ContractDocument.Load("restaurant").Validate("RegistrationStatus", body).IsValid.ShouldBeTrue(body.ToJsonString());
    }

    [Fact]
    public async Task Returned_doc_types_match_the_restaurant_schema()
    {
        var docTypeId = await new OnboardingTestData(fx).DocTypeAsync(PartnerAudience.Restaurant, "health-permit", false, DocTypeStage.Later, Ct);
        using var client = await fx.SignedInAsync("restaurant");
        var body = JsonNode.Parse(await client.GetStringAsync("/v1/r/doc-types", Ct))!.AsArray();
        var doc = body.Single(item => item!["id"]!.GetValue<string>() == docTypeId.ToString())!;
        doc["stage"]!.GetValue<string>().ShouldBe("later");
        doc["uploaded"]!.GetValue<bool>().ShouldBeFalse();

        ContractDocument.Load("restaurant").Validate("DocType", doc).IsValid.ShouldBeTrue(doc.ToJsonString());
    }
}

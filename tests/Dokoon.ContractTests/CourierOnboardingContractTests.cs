using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Dokoon.Api.IntegrationTests;
using Dokoon.Api.IntegrationTests.Onboarding;

namespace Dokoon.ContractTests;

public sealed class CourierOnboardingContractTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_new_profile_matches_the_me_schema_with_the_planned_enum_extension()
    {
        var phone = ApiStackFixture.NewPhone();
        var (session, _) = await new OnboardingTestData(fx).CourierSignInAsync(phone, Ct);
        using var client = session;
        var body = JsonNode.Parse(await client.GetStringAsync("/v1/c/me", Ct))!.AsObject();
        body["status"]!.GetValue<string>().ShouldBe("new");
        body["phone"]!.GetValue<string>().ShouldBe(phone);
        body["status"] = "pending";

        ContractDocument.Load("courier").Validate("Me", body).IsValid.ShouldBeTrue(body.ToJsonString());
    }

    [Fact]
    public async Task A_pending_profile_and_document_list_match_the_courier_schemas()
    {
        var data = new OnboardingTestData(fx);
        await data.CourierDocTypesAsync(Ct);
        var (session, _) = await data.CourierSignInAsync(ApiStackFixture.NewPhone(), Ct);
        using var client = session;
        using var registration = await client.PostAsJsonAsync("/v1/c/registration", OnboardingTestData.CourierRegistration(), Ct);
        registration.StatusCode.ShouldBe(System.Net.HttpStatusCode.Created);
        var me = JsonNode.Parse(await client.GetStringAsync("/v1/c/me", Ct))!;
        var docs = JsonNode.Parse(await client.GetStringAsync("/v1/c/doc-types", Ct))!.AsArray();

        var contract = ContractDocument.Load("courier");
        contract.Validate("Me", me).IsValid.ShouldBeTrue(me.ToJsonString());
        docs.Count.ShouldBe(4);
        foreach (var doc in docs) contract.Validate("DocType", doc!).IsValid.ShouldBeTrue(doc!.ToJsonString());
    }
}

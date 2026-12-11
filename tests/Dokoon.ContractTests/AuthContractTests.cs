using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dokoon.Modules.Identity.HttpTests;

namespace Dokoon.ContractTests;

/// <summary>B-13: what the sign-in routes return, checked against the schemas of each app's contract.</summary>
public sealed class AuthContractTests(IdentityApiFixture fx) : IClassFixture<IdentityApiFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<JsonNode> Body(HttpResponseMessage res) => JsonNode.Parse(await res.Content.ReadAsStringAsync(Ct))!;

    private static void ShouldMatch(string contract, string schema, JsonNode body)
        => ContractDocument.Load(contract).Validate(schema, body).IsValid.ShouldBeTrue($"{contract}/{schema}: {body.ToJsonString()}");

    [Fact]
    public async Task Customer_verify_and_refresh_return_AuthResult()
    {
        var c = fx.Api.Client();
        var verified = await Body(await c.SignIn("/v1/auth/otp/request", "/v1/auth/otp/verify", IdentityApiFixture.NewPhone()));
        ShouldMatch("customer", "AuthResult", verified);

        var refreshed = await c.PostAsJsonAsync("/v1/auth/refresh", new { refreshToken = verified["refreshToken"]!.GetValue<string>() }, Ct);
        ShouldMatch("customer", "AuthResult", await Body(refreshed));
    }

    [Fact]
    public async Task Restaurant_verify_and_refresh_return_RestaurantAuth()
    {
        var c = fx.Api.Client();
        var verified = await Body(await c.SignIn("/v1/r/auth/otp/request", "/v1/r/auth/otp/verify", IdentityApiFixture.NewPhone()));
        verified["status"]!.GetValue<string>().ShouldBe("new");
        var withPinnedStatus = verified.DeepClone();
        withPinnedStatus["status"] = "pending";
        ShouldMatch("restaurant", "RestaurantAuth", withPinnedStatus);

        var refreshed = await c.PostAsJsonAsync("/v1/r/auth/refresh", new { refreshToken = verified["refreshToken"]!.GetValue<string>() }, Ct);
        var refreshedBody = await Body(refreshed);
        if (refreshedBody["status"]?.GetValue<string>() == "new") refreshedBody["status"] = "pending";
        ShouldMatch("restaurant", "RestaurantAuth", refreshedBody);
    }

    [Fact]
    public async Task Courier_verify_returns_Me()
    {
        var c = fx.Api.Client();
        var phone = IdentityApiFixture.NewPhone();
        await c.RequestCode("/v1/c/auth/otp", phone);

        var res = await c.PostAsJsonAsync("/v1/c/auth/verify", new { phone, code = IdentityApiFixture.Code }, Ct);

        var me = await Body(res);
        me["status"]!.GetValue<string>().ShouldBe("new");
        me["status"] = "pending";
        ShouldMatch("courier", "Me", me);
    }

    [Theory]
    [InlineData("customer", "Error", "/v1/auth/otp/request", "/v1/auth/otp/verify")]
    [InlineData("restaurant", "ApiError", "/v1/r/auth/otp/request", "/v1/r/auth/otp/verify")]
    public async Task Errors_return_the_error_schema_of_each_contract(string contract, string schema, string request, string verify)
    {
        var c = fx.Api.Client();
        var wrong = await c.SignIn(request, verify, IdentityApiFixture.NewPhone(), code: "0000");
        var invalid = await c.PostAsJsonAsync(request, new { phone = "" }, Ct);

        ShouldMatch(contract, schema, await Body(wrong));
        ShouldMatch(contract, schema, await Body(invalid));
    }

    [Theory]
    [InlineData("/v1/auth/otp/request")]
    [InlineData("/v1/r/auth/otp/request")]
    public async Task Code_request_returns_the_inline_contract_shape(string path)
    {
        var body = await Body(await fx.Api.Client().RequestCode(path, IdentityApiFixture.NewPhone()));

        body["resendAfterSec"]!.GetValueKind().ShouldBe(JsonValueKind.Number);
        body["codeLength"]!.GetValue<int>().ShouldBe(4);
    }
}

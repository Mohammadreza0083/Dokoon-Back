using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.Tests.Infrastructure;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.BuildingBlocks.Web.Security;

namespace Dokoon.Api.Tests.Security;

public sealed class AccessTokenAuthenticationTests
{
    private static readonly AccessPrincipal Customer = new(Guid.Parse("0192a000-0000-7000-8000-000000000001"), "customer", Guid.Parse("0192a000-0000-7000-8000-0000000000a1"));
    private static readonly AccessPrincipal Admin = new(Guid.Parse("0192a000-0000-7000-8000-000000000002"), "admin", Guid.Parse("0192a000-0000-7000-8000-0000000000a2"));
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DokoonApiFactory Factory()
    {
        var factory = new DokoonApiFactory("Production");
        factory.Tokens.Accept("good-token", Customer);
        factory.Tokens.Accept("admin-token", Admin);
        return factory;
    }

    private static HttpRequestMessage Get(string path, string? bearer = null, string? cookie = null, string scheme = "Bearer")
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (bearer is not null) request.Headers.Authorization = new AuthenticationHeaderValue(scheme, bearer);
        if (cookie is not null) request.Headers.Add("Cookie", $"{SessionCookie.CustomerName}={cookie}");
        return request;
    }

    [Fact]
    public async Task A_valid_bearer_token_authenticates_and_exposes_the_session_claims()
    {
        using var f = Factory();

        var response = await f.Https().SendAsync(Get("/v1/__test/whoami", bearer: "good-token"), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        body.GetProperty("sub").GetString().ShouldBe(Customer.UserId.ToString());
        body.GetProperty("audience").GetString().ShouldBe("customer");
        body.GetProperty("sid").GetString().ShouldBe(Customer.SessionId.ToString());
    }

    [Fact]
    public async Task An_unknown_bearer_token_is_401_with_the_contract_body()
    {
        using var f = Factory();

        var response = await f.Https().SendAsync(Get("/v1/__test/protected", bearer: "forged"), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        body.GetProperty("code").GetString().ShouldBe("UNAUTHORIZED");
        body.GetProperty("message").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task A_revoked_token_is_rejected_on_the_very_next_request()
    {
        using var f = Factory();
        var client = f.Https();
        (await client.SendAsync(Get("/v1/__test/protected", bearer: "good-token"), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        f.Tokens.Revoke("good-token");

        (await client.SendAsync(Get("/v1/__test/protected", bearer: "good-token"), Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task The_session_cookie_authenticates_when_there_is_no_authorization_header()
    {
        using var f = Factory();
        (await f.Https().SendAsync(Get("/v1/__test/protected", cookie: "good-token"), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_cookie_is_ignored_when_an_authorization_header_is_present()
    {
        using var f = Factory();

        var response = await f.Https().SendAsync(Get("/v1/__test/protected", bearer: "forged", cookie: "good-token"), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_non_bearer_authorization_scheme_never_falls_back_to_the_cookie()
    {
        using var f = Factory();

        var response = await f.Https().SendAsync(Get("/v1/__test/protected", bearer: "good-token", cookie: "good-token", scheme: "Basic"), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task The_admin_policy_needs_the_admin_audience()
    {
        using var f = Factory();
        var client = f.Https();

        (await client.SendAsync(Get("/v1/__test/admin-only", bearer: "good-token"), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await client.SendAsync(Get("/v1/__test/admin-only", bearer: "admin-token"), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_request_without_any_token_stays_unauthorized_and_anonymous_routes_stay_open()
    {
        using var f = Factory();
        var client = f.Https();

        (await client.SendAsync(Get("/v1/__test/protected"), Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.SendAsync(Get("/v1/__test/ok", bearer: "forged"), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Tokens_never_reach_the_logs()
    {
        using var f = Factory();
        var client = f.Https();

        await client.SendAsync(Get("/v1/__test/protected", bearer: "leaky-forged-token"), Ct);
        await client.SendAsync(Get("/v1/__test/protected", cookie: "leaky-cookie-token"), Ct);
        await client.SendAsync(Get("/v1/__test/protected", bearer: "good-token"), Ct);

        f.Logs.Rendered.ShouldNotContain(r => r.Contains("leaky-forged-token") || r.Contains("leaky-cookie-token") || r.Contains("good-token"));
        f.Logs.Events.SelectMany(e => e.Properties.Values).Select(v => v.ToString())
            .ShouldNotContain(v => v.Contains("leaky-forged-token") || v.Contains("leaky-cookie-token") || v.Contains("good-token"));
    }
}

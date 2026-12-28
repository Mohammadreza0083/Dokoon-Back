using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Dokoon.Api.Tests.Infrastructure;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.BuildingBlocks.Web.Security;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Dokoon.Api.Tests.Security;

public sealed class CsrfTests
{
    private const string Allowed = "https://loghmechiapp.ir";
    private const string SessionToken = "opaque-test-session";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static HttpClient Browser(DokoonApiFactory f)
        // Cookies are managed by hand so the session cookie and the antiforgery cookie travel together.
        => f.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = false });

    private static async Task<(HttpClient Client, string Token)> SignedInBrowser(DokoonApiFactory f)
    {
        f.Tokens.Accept(SessionToken, new AccessPrincipal(Guid.CreateVersion7(), "customer", Guid.CreateVersion7()));
        var c = Browser(f);
        var session = $"{SessionCookie.CustomerName}={SessionToken}";

        // The antiforgery token is bound to the signed-in user, so it is fetched with the session cookie.
        using var tokenRequest = new HttpRequestMessage(HttpMethod.Get, "/v1/__test/csrf");
        tokenRequest.Headers.Add("Cookie", session);
        var res = await c.SendAsync(tokenRequest, Ct);
        var token = (await res.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("token").GetString()!;
        var xsrf = res.Headers.GetValues("Set-Cookie").Single(h => h.StartsWith(SessionCookie.CsrfCookie + "=")).Split(';')[0];
        c.DefaultRequestHeaders.Add("Cookie", $"{xsrf}; {session}");
        return (c, token);
    }

    private static HttpRequestMessage Post(string? origin, string? token, string contentType = "application/json")
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/v1/__test/state") { Content = new StringContent("{}", Encoding.UTF8, contentType) };
        if (origin is not null) req.Headers.Add("Origin", origin);
        if (token is not null) req.Headers.Add(SessionCookie.CsrfHeader, token);
        return req;
    }

    [Fact]
    public async Task Cookie_request_with_valid_token_origin_and_json_passes()
    {
        using var f = new DokoonApiFactory("Production");
        var (c, token) = await SignedInBrowser(f);
        (await c.SendAsync(Post(Allowed, token), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    public static TheoryData<string?, bool, string> Refused => new()
    {
        { Allowed, false, "application/json" },                         // no token
        { "https://evil.example", true, "application/json" },           // foreign origin
        { null, true, "application/json" },                             // no origin
        { Allowed, true, "application/x-www-form-urlencoded" },         // form post
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public async Task Cookie_request_is_refused(string? origin, bool withToken, string contentType)
    {
        using var f = new DokoonApiFactory("Production");
        var (c, token) = await SignedInBrowser(f);

        var res = await c.SendAsync(Post(origin, withToken ? token : null, contentType), Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await res.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString().ShouldBe("FORBIDDEN");
        f.Logs.Rendered.ShouldContain(r => r.StartsWith("CSRF validation failed"));
    }

    [Fact]
    public async Task Bearer_request_without_cookie_is_not_subject_to_csrf()
    {
        using var f = new DokoonApiFactory("Production");
        var req = Post(origin: null, token: null);
        req.Headers.Authorization = new("Bearer", "opaque-test-token");
        (await f.Https().SendAsync(req, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_session_cookie_that_authenticates_nobody_grants_nothing_and_is_not_checked()
    {
        // An expired or revoked session cookie makes the caller anonymous: anonymous routes behave as
        // without the cookie, and protected routes answer 401 before any filter runs.
        using var f = new DokoonApiFactory("Production");
        var c = Browser(f);
        var req = Post("https://evil.example", token: null);
        req.Headers.Add("Cookie", $"{SessionCookie.CustomerName}=unknown-session");

        (await c.SendAsync(req, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    public static TheoryData<string?, string> RefusedRefresh => new()
    {
        { "https://evil.example", "application/json" },   // foreign origin
        { null, "application/json" },                     // no origin
        { Allowed, "text/plain" },                        // a simple request that skips the CORS preflight
    };

    [Theory]
    [MemberData(nameof(RefusedRefresh))]
    public async Task A_refresh_cookie_needs_an_allowed_origin_and_json(string? origin, string contentType)
    {
        using var f = new DokoonApiFactory("Production");
        var c = Browser(f);
        var req = Post(origin, token: null, contentType);
        req.Headers.Add("Cookie", $"{SessionCookie.CustomerRefreshName}=some-refresh-token");

        var res = await c.SendAsync(req, Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        f.Logs.Rendered.ShouldContain(r => r.StartsWith("CSRF validation failed"));
    }

    [Fact]
    public async Task A_refresh_cookie_from_an_allowed_origin_with_json_passes()
    {
        // The refresh cookie is sent while signed out (the access token has expired), so there is no
        // signed-in user to bind an antiforgery token to: SameSite=Strict, the origin and the JSON
        // preflight protect it.
        using var f = new DokoonApiFactory("Production");
        var c = Browser(f);
        var req = Post(Allowed, token: null);
        req.Headers.Add("Cookie", $"{SessionCookie.CustomerRefreshName}=some-refresh-token");

        (await c.SendAsync(req, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}

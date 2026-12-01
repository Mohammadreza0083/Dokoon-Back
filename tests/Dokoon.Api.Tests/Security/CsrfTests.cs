using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Dokoon.Api.Tests.Infrastructure;
using Dokoon.BuildingBlocks.Web.Security;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Dokoon.Api.Tests.Security;

public sealed class CsrfTests
{
    private const string Allowed = "https://dokoonapp.ir";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(HttpClient Client, string Token)> SignedInBrowser(DokoonApiFactory f)
    {
        // Cookies are managed by hand so the session cookie and the antiforgery cookie travel together.
        var c = f.CreateClient(new WebApplicationFactoryClientOptions
            { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = false });
        var res = await c.GetAsync("/v1/__test/csrf", Ct);
        var token = (await res.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("token").GetString()!;
        var xsrf = res.Headers.GetValues("Set-Cookie").Single(h => h.StartsWith(SessionCookie.CsrfCookie + "=")).Split(';')[0];
        c.DefaultRequestHeaders.Add("Cookie", $"{xsrf}; {SessionCookie.Name}=opaque-test-session");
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
}

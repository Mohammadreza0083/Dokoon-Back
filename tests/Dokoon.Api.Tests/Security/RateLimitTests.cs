using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.Tests.Infrastructure;
using Dokoon.BuildingBlocks.Web.Security;
using Serilog.Events;

namespace Dokoon.Api.Tests.Security;

public sealed class RateLimitTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Third_call_over_budget_gets_contract_429()
    {
        using var f = new DokoonApiFactory("Production", new() { ["RateLimiting:Budgets:General"] = "2" });
        var c = f.Https();
        (await c.GetAsync("/v1/__test/ok", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await c.GetAsync("/v1/__test/ok", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var res = await c.GetAsync("/v1/__test/ok", Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        int.Parse(res.Headers.GetValues("Retry-After").Single()).ShouldBeGreaterThan(0);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>(Ct);
        body.GetProperty("code").GetString().ShouldBe("RATE_LIMITED");
        f.Logs.Events.ShouldContain(e => e.Level == LogEventLevel.Warning && e.MessageTemplate.Text.StartsWith("Rate limit exceeded"));
    }

    [Fact]
    public async Task Health_is_never_limited()
    {
        using var f = new DokoonApiFactory("Production", new() { ["RateLimiting:Budgets:General"] = "1" });
        var c = f.Https();
        for (var i = 0; i < 5; i++) (await c.GetAsync("/health/live", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("/health/anything")]
    [InlineData("/health")]
    [InlineData("/health/live/extra")]
    public async Task Only_the_real_probe_routes_are_exempt_from_limits(string path)
    {
        using var f = new DokoonApiFactory("Production", new Dictionary<string, string?> { ["RateLimiting:Budgets:General"] = "1" });
        var c = f.Https();
        await c.GetAsync(path, Ct);
        (await c.GetAsync(path, Ct)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Named_policy_applies_on_top_of_global()
    {
        using var f = new DokoonApiFactory("Production", new() { ["RateLimiting:Budgets:Otp"] = "1" });
        var c = f.Https();
        (await c.GetAsync("/v1/__test/otp", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await c.GetAsync("/v1/__test/otp", Ct)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await c.GetAsync("/v1/__test/ok", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task With_no_known_proxy_forwarded_headers_are_ignored_from_everyone()
    {
        // ASP.NET Core trusts every caller when its known-proxy lists are empty: this proves we do not.
        using var f = new DokoonApiFactory("Production", new Dictionary<string, string?> { ["RateLimiting:Budgets:General"] = "1" });
        var c = f.Https();
        HttpRequestMessage Req(string xff) => new(HttpMethod.Get, "/v1/__test/ok")
        { Headers = { { "X-Test-Remote-IP", "203.0.113.9" }, { "X-Forwarded-For", xff } } };

        (await c.SendAsync(Req("198.51.100.1"), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await c.SendAsync(Req("198.51.100.2"), Ct)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task RateLimit_partitions_by_forwarded_ip_only_from_trusted_proxy()
    {
        using var f = new DokoonApiFactory("Production", new()
        {
            ["RateLimiting:Budgets:General"] = "1",
            ["ForwardedHeaders:KnownProxies:0"] = "10.0.0.1",
        });
        var c = f.Https();
        HttpRequestMessage Req(string peer, string xff) => new(HttpMethod.Get, "/v1/__test/ok")
        { Headers = { { "X-Test-Remote-IP", peer }, { "X-Forwarded-For", xff } } };

        // Behind the trusted proxy: two real clients get separate budgets.
        (await c.SendAsync(Req("10.0.0.1", "198.51.100.1"), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await c.SendAsync(Req("10.0.0.1", "198.51.100.2"), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // An untrusted peer cannot escape its budget by rotating X-Forwarded-For.
        (await c.SendAsync(Req("203.0.113.9", "198.51.100.3"), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await c.SendAsync(Req("203.0.113.9", "198.51.100.4"), Ct)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }
}

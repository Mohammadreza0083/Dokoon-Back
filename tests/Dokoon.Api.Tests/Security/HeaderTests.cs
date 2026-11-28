using System.Net;
using Dokoon.Api.Tests.Infrastructure;

namespace Dokoon.Api.Tests.Security;

public sealed class HeaderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly Dictionary<string, string> Expected = new()
    {
        ["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'",
        ["X-Content-Type-Options"] = "nosniff",
        ["X-Frame-Options"] = "DENY",
        ["Referrer-Policy"] = "no-referrer",
        ["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()",
        ["Cross-Origin-Opener-Policy"] = "same-origin",
    };

    private static void AssertSecurityHeaders(HttpResponseMessage res)
    {
        foreach (var (name, value) in Expected)
            res.Headers.TryGetValues(name, out var v).ShouldBeTrue($"{name} missing on {(int)res.StatusCode}");
        foreach (var (name, value) in Expected)
            res.Headers.GetValues(name).Single().ShouldBe(value);
        res.Headers.CacheControl!.NoStore.ShouldBeTrue();
        res.Headers.Contains("Server").ShouldBeFalse();
    }

    [Theory]
    [InlineData("/v1/__test/ok", 200)]
    [InlineData("/v1/does-not-exist", 404)]
    [InlineData("/v1/__test/throw", 500)]
    [InlineData("/v1/__test/protected", 401)]
    [InlineData("/health/live", 200)]
    public async Task Every_response_carries_security_headers(string path, int status)
    {
        using var f = new DokoonApiFactory("Production");
        var res = await f.Https().GetAsync(path, Ct);
        ((int)res.StatusCode).ShouldBe(status);
        AssertSecurityHeaders(res);
    }

    [Fact]
    public async Task Rate_limited_response_carries_security_headers()
    {
        using var f = new DokoonApiFactory("Production", new() { ["RateLimiting:Budgets:General"] = "1" });
        var c = f.Https();
        await c.GetAsync("/v1/__test/ok", Ct);
        var res = await c.GetAsync("/v1/__test/ok", Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        AssertSecurityHeaders(res);
    }

    [Fact]
    public async Task Hsts_is_sent_on_https_outside_development_only()
    {
        using var prod = new DokoonApiFactory("Production");
        (await prod.Https().GetAsync("/v1/__test/ok", Ct)).Headers.GetValues("Strict-Transport-Security").Single()
            .ShouldBe("max-age=31536000; includeSubDomains");

        using var dev = new DokoonApiFactory("Development");
        (await dev.Https().GetAsync("/v1/__test/ok", Ct)).Headers.Contains("Strict-Transport-Security").ShouldBeFalse();
    }
}

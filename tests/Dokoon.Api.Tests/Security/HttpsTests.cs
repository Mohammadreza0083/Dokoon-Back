using System.Net;
using Dokoon.Api.Tests.Infrastructure;

namespace Dokoon.Api.Tests.Security;

public sealed class HttpsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Plain_http_is_redirected_permanently_in_production()
    {
        using var f = new DokoonApiFactory("Production");
        var res = await f.Http().GetAsync("/v1/__test/ok", Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.PermanentRedirect);
        res.Headers.Location!.Scheme.ShouldBe("https");
    }

    [Fact]
    public async Task Health_probe_over_http_is_not_redirected()
    {
        using var f = new DokoonApiFactory("Production");
        (await f.Http().GetAsync("/health/live", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Forwarded_proto_from_untrusted_peer_is_ignored()
    {
        using var f = new DokoonApiFactory("Production", new() { ["ForwardedHeaders:KnownProxies:0"] = "10.0.0.1" });
        var req = new HttpRequestMessage(HttpMethod.Get, "/v1/__test/ok")
            { Headers = { { "X-Forwarded-Proto", "https" }, { "X-Test-Remote-IP", "203.0.113.9" } } };
        (await f.Http().SendAsync(req, Ct)).StatusCode.ShouldBe(HttpStatusCode.PermanentRedirect);
    }

    [Fact]
    public async Task Forwarded_proto_from_trusted_proxy_is_honoured()
    {
        using var f = new DokoonApiFactory("Production", new() { ["ForwardedHeaders:KnownProxies:0"] = "10.0.0.1" });
        var req = new HttpRequestMessage(HttpMethod.Get, "/v1/__test/ok")
            { Headers = { { "X-Forwarded-Proto", "https" }, { "X-Test-Remote-IP", "10.0.0.1" } } };
        (await f.Http().SendAsync(req, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}

using Dokoon.Api.Tests.Infrastructure;

namespace Dokoon.Api.Tests.Security;

/// <summary>
/// B-59 (KAN-75): the site and the courier PWA send X-Loghmechi-Client on every call and X-CSRF-Token on
/// writes, from another origin with credentials, so the preflight must allow both headers.
/// </summary>
public sealed class SiteCorsTests(DokoonApiFactory f) : IClassFixture<DokoonApiFactory>
{
    private async Task<HttpResponseMessage> Preflight(string origin, string headers)
    {
        var req = new HttpRequestMessage(HttpMethod.Options, "/v1/__test/ok");
        req.Headers.Add("Origin", origin);
        req.Headers.Add("Access-Control-Request-Method", "POST");
        req.Headers.Add("Access-Control-Request-Headers", headers);
        return await f.Https().SendAsync(req, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("https://loghmechiapp.ir")]
    [InlineData("https://courier.loghmechiapp.ir")]
    public async Task The_preflight_allows_the_client_and_csrf_headers_with_credentials(string origin)
    {
        var res = await Preflight(origin, "content-type,x-loghmechi-client,x-csrf-token");

        res.Headers.GetValues("Access-Control-Allow-Origin").Single().ShouldBe(origin);
        res.Headers.GetValues("Access-Control-Allow-Credentials").Single().ShouldBe("true");
        var allowed = string.Join(',', res.Headers.GetValues("Access-Control-Allow-Headers")).ToLowerInvariant();
        allowed.ShouldContain("x-loghmechi-client");
        allowed.ShouldContain("x-csrf-token");
    }

    [Fact]
    public async Task The_old_xsrf_header_name_is_no_longer_allowed()
    {
        var res = await Preflight("https://loghmechiapp.ir", "x-xsrf-token");

        var allowed = res.Headers.TryGetValues("Access-Control-Allow-Headers", out var h) ? string.Join(',', h).ToLowerInvariant() : string.Empty;
        allowed.ShouldNotContain("x-xsrf-token");
    }
}

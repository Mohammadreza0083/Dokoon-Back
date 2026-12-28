using Dokoon.Api.Tests.Infrastructure;

namespace Dokoon.Api.Tests.Security;

public sealed class CorsTests(DokoonApiFactory f) : IClassFixture<DokoonApiFactory>
{
    private async Task<HttpResponseMessage> Preflight(string origin)
    {
        var req = new HttpRequestMessage(HttpMethod.Options, "/v1/__test/ok");
        req.Headers.Add("Origin", origin);
        req.Headers.Add("Access-Control-Request-Method", "POST");
        req.Headers.Add("Access-Control-Request-Headers", "authorization,content-type,idempotency-key");
        return await f.Https().SendAsync(req, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("https://loghmechiapp.ir")]
    [InlineData("https://app.loghmechiapp.ir")]
    [InlineData("https://panel.loghmechiapp.ir")]
    [InlineData("https://courier.loghmechiapp.ir")]
    [InlineData("https://admin.loghmechiapp.ir")]
    public async Task Allowed_origin_gets_cors_headers(string origin)
    {
        var res = await Preflight(origin);
        res.Headers.GetValues("Access-Control-Allow-Origin").Single().ShouldBe(origin);
        res.Headers.GetValues("Access-Control-Allow-Credentials").Single().ShouldBe("true");
    }

    [Fact]
    public async Task Cors_allows_capacitor_android_origin()
        => (await Preflight("https://localhost")).Headers.GetValues("Access-Control-Allow-Origin").Single().ShouldBe("https://localhost");

    [Theory]
    [InlineData("https://evil.example")]
    [InlineData("https://loghmechiapp.ir.evil.example")]
    [InlineData("http://loghmechiapp.ir")]
    [InlineData("https://dokoonapp.ir")]
    [InlineData("https://admin.dokoonapp.ir")]
    [InlineData("null")]
    public async Task Unknown_origin_gets_no_cors_headers(string origin)
        => (await Preflight(origin)).Headers.Contains("Access-Control-Allow-Origin").ShouldBeFalse();
}

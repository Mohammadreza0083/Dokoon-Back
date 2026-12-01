using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.Tests.Infrastructure;

namespace Dokoon.Api.Tests;

public sealed class ApiDocsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Development_serves_openapi_document_with_v1_server_and_error_schema()
    {
        using var f = new DokoonApiFactory("Development");
        var doc = await f.Https().GetFromJsonAsync<JsonElement>("/openapi/v1.json", Ct);

        doc.GetProperty("openapi").GetString()!.ShouldStartWith("3.1");
        doc.GetProperty("servers")[0].GetProperty("url").GetString().ShouldBe("/v1");
        var error = doc.GetProperty("components").GetProperty("schemas").GetProperty("Error");
        error.GetProperty("required").EnumerateArray().Select(x => x.GetString()).ShouldBe(["code", "message"], ignoreOrder: true);
    }

    [Fact]
    public async Task Development_serves_scalar()
    {
        using var f = new DokoonApiFactory("Development");
        var res = await f.Https(redirects: true).GetAsync("/scalar", Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        res.Content.Headers.ContentType!.MediaType.ShouldBe("text/html");
    }

    [Fact]
    public async Task Scalar_does_not_reach_out_to_third_parties()
    {
        using var f = new DokoonApiFactory("Development");
        var html = await f.Https(redirects: true).GetStringAsync("/scalar", Ct);

        html.ShouldContain("\"telemetry\":false");
        html.ShouldContain("\"agent\":{\"disabled\":true");
        html.ShouldContain("\"mcp\":{\"disabled\":true");
        html.ShouldNotContain("https://");
    }

    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/scalar")]
    public async Task Production_docs_require_admin(string path)
    {
        using var f = new DokoonApiFactory("Production");
        var res = await f.Https().GetAsync(path, Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await res.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString().ShouldBe("UNAUTHORIZED");
    }
}

using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.Tests.Infrastructure;

namespace Dokoon.Api.Tests;

/// <summary>B-59 (KAN-75): the cookie session of the site is visible in the OpenAPI document.</summary>
public sealed class SiteSessionApiDocsTests(DokoonApiFactory f) : IClassFixture<DokoonApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<JsonElement> Doc() => await f.Https().GetFromJsonAsync<JsonElement>("/openapi/v1.json", Ct);

    [Fact]
    public async Task A_cookie_security_scheme_is_declared_next_to_bearer()
    {
        var schemes = (await Doc()).GetProperty("components").GetProperty("securitySchemes");

        var cookie = schemes.GetProperty("cookieAuth");
        cookie.GetProperty("type").GetString().ShouldBe("apiKey");
        cookie.GetProperty("in").GetString().ShouldBe("cookie");
    }

    [Theory]
    [InlineData("/auth/csrf")]
    [InlineData("/r/auth/csrf")]
    public async Task The_site_csrf_routes_are_documented(string path)
    {
        (await Doc()).GetProperty("paths").TryGetProperty(path, out var item).ShouldBeTrue($"{path} is not in the OpenAPI document");
        item.GetProperty("get").GetProperty("summary").GetString().ShouldNotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("/auth/otp/verify")]
    [InlineData("/auth/refresh")]
    [InlineData("/r/auth/otp/verify")]
    [InlineData("/r/auth/refresh")]
    public async Task Verify_and_refresh_declare_the_client_header(string path)
    {
        var post = (await Doc()).GetProperty("paths").GetProperty(path).GetProperty("post");

        post.TryGetProperty("parameters", out var parameters).ShouldBeTrue();
        parameters.EnumerateArray().ShouldContain(p => p.GetProperty("name").GetString() == "X-Loghmechi-Client"
                                                       && p.GetProperty("in").GetString() == "header");
    }
}

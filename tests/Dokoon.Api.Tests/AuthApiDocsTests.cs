using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.Tests.Infrastructure;

namespace Dokoon.Api.Tests;

/// <summary>B-13: the sign-in routes are documented for Scalar (summary, description, tag, responses).</summary>
public sealed class AuthApiDocsTests(DokoonApiFactory f) : IClassFixture<DokoonApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, string[]> Routes => new()
    {
        { "/auth/otp/request", ["200", "422", "429"] },
        { "/auth/otp/verify", ["200", "400", "422", "429"] },
        { "/auth/refresh", ["200", "401", "422", "429"] },
        { "/auth/logout", ["204", "401", "429"] },
        { "/r/auth/otp/request", ["200", "422", "429"] },
        { "/r/auth/otp/verify", ["200", "400", "422", "429"] },
        { "/r/auth/refresh", ["200", "401", "422", "429"] },
        { "/r/auth/logout", ["204", "401", "429"] },
        { "/c/auth/otp", ["204", "422", "429"] },
        { "/c/auth/verify", ["200", "401", "422", "429"] },
        { "/c/auth/refresh", ["204", "401", "403", "429"] },
        { "/c/auth/logout", ["204", "401", "403", "429"] },
    };

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Every_auth_route_is_documented_with_its_responses(string path, string[] statuses)
    {
        var doc = await f.Https().GetFromJsonAsync<JsonElement>("/openapi/v1.json", Ct);

        doc.GetProperty("paths").TryGetProperty(path, out var item).ShouldBeTrue($"{path} is not in the OpenAPI document");
        var post = item.GetProperty("post");
        post.GetProperty("summary").GetString().ShouldNotBeNullOrWhiteSpace();
        post.GetProperty("description").GetString().ShouldNotBeNullOrWhiteSpace();
        post.GetProperty("tags")[0].GetString().ShouldBe("auth");
        var responses = post.GetProperty("responses").EnumerateObject().Select(p => p.Name).ToArray();
        foreach (var status in statuses) responses.ShouldContain(status, $"{path} does not document {status}");
    }

    [Fact]
    public async Task The_csrf_token_route_is_documented()
    {
        var doc = await f.Https().GetFromJsonAsync<JsonElement>("/openapi/v1.json", Ct);

        doc.GetProperty("paths").GetProperty("/c/auth/csrf").GetProperty("get").GetProperty("summary").GetString().ShouldNotBeNullOrWhiteSpace();
    }
}

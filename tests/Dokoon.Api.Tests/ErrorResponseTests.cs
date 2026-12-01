using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Dokoon.Api.Tests.Infrastructure;

namespace Dokoon.Api.Tests;

public sealed class ErrorResponseTests : IClassFixture<DokoonApiFactory>
{
    private readonly HttpClient _client;
    public ErrorResponseTests(DokoonApiFactory f) => _client = f.Https();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Test_module_endpoints_are_mounted_under_v1()
        => (await _client.GetAsync("/v1/__test/ok", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

    [Fact]
    public async Task Unknown_route_returns_not_found_problem()
    {
        var res = await _client.GetAsync("/v1/does-not-exist", Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>(Ct);
        body.GetProperty("code").GetString().ShouldBe("NOT_FOUND");
        body.GetProperty("message").GetString().ShouldBe("The requested item was not found.");
        body.TryGetProperty("traceId", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Unhandled_exception_returns_server_error_without_internals()
    {
        var res = await _client.GetAsync("/v1/__test/throw", Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        var text = await res.Content.ReadAsStringAsync(Ct);
        text.ShouldNotContain("boom-internal-detail");
        text.ShouldNotContain("InvalidOperationException");
        text.ShouldNotContain(" at ");
        JsonDocument.Parse(text).RootElement.GetProperty("code").GetString().ShouldBe("SERVER_ERROR");
    }

    [Fact]
    public async Task Malformed_json_returns_bad_request_problem()
    {
        var res = await _client.PostAsync("/v1/__test/echo", new StringContent("{\"name\":", Encoding.UTF8, "application/json"), Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var text = await res.Content.ReadAsStringAsync(Ct);
        text.ShouldNotContain("System.");
        JsonDocument.Parse(text).RootElement.GetProperty("code").GetString().ShouldBe("BAD_REQUEST");
    }

    [Fact]
    public async Task Wrong_content_type_is_not_a_server_error()
    {
        var res = await _client.PostAsync("/v1/__test/echo", new StringContent("name=x", Encoding.UTF8, "application/x-www-form-urlencoded"), Ct);
        ((int)res.StatusCode).ShouldBeInRange(400, 499);
        (await res.Content.ReadFromJsonAsync<JsonElement>(Ct)).TryGetProperty("code", out _).ShouldBeTrue();
    }
}

using Dokoon.Api.Tests.Infrastructure;
using Serilog.Events;

namespace Dokoon.Api.Tests;

public sealed class ObservabilityTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Generates_correlation_id_when_absent()
    {
        using var f = new DokoonApiFactory();
        var res = await f.Https().GetAsync("/v1/__test/ok", Ct);
        res.Headers.GetValues("X-Correlation-Id").Single().ShouldMatch("^[a-f0-9]{32}$");
    }

    [Fact]
    public async Task Echoes_valid_correlation_id_and_logs_it()
    {
        using var f = new DokoonApiFactory();
        var req = new HttpRequestMessage(HttpMethod.Get, "/v1/__test/ok") { Headers = { { "X-Correlation-Id", "abc-123" } } };
        var res = await f.Https().SendAsync(req, Ct);

        res.Headers.GetValues("X-Correlation-Id").Single().ShouldBe("abc-123");
        f.Logs.Events.ShouldContain(e => e.Properties.ContainsKey("CorrelationId")
            && ((ScalarValue)e.Properties["CorrelationId"]).Value!.ToString() == "abc-123");
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("semi;colon")]
    [InlineData("toolong-aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task Invalid_correlation_id_is_replaced(string bad)
    {
        using var f = new DokoonApiFactory();
        var req = new HttpRequestMessage(HttpMethod.Get, "/v1/__test/ok");
        req.Headers.TryAddWithoutValidation("X-Correlation-Id", bad);
        var res = await f.Https().SendAsync(req, Ct);

        res.Headers.GetValues("X-Correlation-Id").Single().ShouldMatch("^[a-f0-9]{32}$");
        f.Logs.Rendered.ShouldNotContain(r => r.Contains(bad));
    }

    [Fact]
    public async Task Phone_numbers_are_masked_in_logs()
    {
        using var f = new DokoonApiFactory();
        await f.Https().GetAsync("/v1/__test/log-phone", Ct);
        f.Logs.Rendered.ShouldContain(r => r.Contains("0912***6789"));
        f.Logs.Rendered.ShouldNotContain(r => r.Contains("09123456789"));
    }

    [Fact]
    public async Task Query_strings_never_reach_the_logs()
    {
        using var f = new DokoonApiFactory();
        await f.Https().GetAsync("/v1/__test/ok?token=abc123secret", Ct);
        f.Logs.Events.ShouldContain(e => e.MessageTemplate.Text.StartsWith("HTTP "));
        f.Logs.Rendered.ShouldNotContain(r => r.Contains("abc123secret"));
    }
}

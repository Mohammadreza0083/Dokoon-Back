using System.Text.Json;

namespace Dokoon.RepoTests;

public sealed class DashboardTests
{
    [Fact]
    public void Api_dashboard_is_valid_json_with_core_panels()
    {
        using var doc = JsonDocument.Parse(RepoFiles.Read("deploy/grafana/dashboards/api-overview.json"));
        var titles = doc.RootElement.GetProperty("panels").EnumerateArray().Select(p => p.GetProperty("title").GetString()).ToArray();
        titles.ShouldContain("Error rate (5xx)");
        titles.ShouldContain("Request latency p95");
        titles.ShouldContain("Rate-limited requests (429)");
        titles.ShouldContain("Warnings by source");
    }

    [Fact]
    public void Grafana_provisions_loki_datasource()
        => RepoFiles.Read("deploy/grafana/provisioning/datasources/loki.yml").ShouldContain("http://loki:3100");
}

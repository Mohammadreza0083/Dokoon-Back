namespace Dokoon.RepoTests;

public sealed class PerfTests
{
    [Fact]
    public void Perf_workflow_runs_smoke_on_pull_requests_and_nightly_on_staging()
    {
        var text = RepoFiles.Read(".github/workflows/perf.yml");
        text.ShouldContain("pull_request");
        text.ShouldMatch(@"schedule:\s*\n\s*-\s*cron:");
        text.ShouldContain("perf/k6/smoke/health.js");
        text.ShouldContain("perf/k6/selftest/lib.test.js");
        text.ShouldMatch(@"runs-on:\s*\[\s*self-hosted\s*,\s*iran\s*,\s*staging\s*\]");
    }

    [Fact]
    public void Smoke_script_uses_shared_thresholds()
    {
        var text = RepoFiles.Read("perf/k6/smoke/health.js");
        text.ShouldContain("from '../lib/thresholds.js'");
        text.ShouldContain("from '../lib/config.js'");
        text.ShouldContain("/health/live");
    }

    [Fact]
    public void No_dev_otp_code_is_hard_coded()
        => Directory.GetFiles(Path.Combine(RepoFiles.Root, "perf/k6"), "*.js", SearchOption.AllDirectories)
            .Select(File.ReadAllText).ShouldAllBe(t => !t.Contains("'1234'") && !t.Contains("\"1234\""));

    [Theory]
    [InlineData("otp-request.js")]
    [InlineData("otp-verify.js")]
    [InlineData("refresh.js")]
    public void Every_auth_endpoint_has_a_k6_script_with_shared_write_thresholds(string file)
    {
        var text = RepoFiles.Read($"perf/k6/identity/{file}");
        text.ShouldContain("from '../lib/thresholds.js'");
        text.ShouldContain("from '../lib/config.js'");
        text.ShouldContain("writeThresholds(");
        text.ShouldContain("export const options");
    }

    [Fact]
    public void The_courier_helper_expects_204_and_reads_no_token_from_the_body()
        => RepoFiles.Read("perf/k6/lib/auth.js")
            .ShouldContain("courier: { request: '/c/auth/otp', verify: '/c/auth/verify', requestStatus: 204, cookies: true }");

    [Theory]
    [InlineData("geo/cities.js", "readThresholds(")]
    [InlineData("geo/zone-check.js", "readThresholds(")]
    [InlineData("content/app-config.js", "readThresholds(")]
    [InlineData("content/doc-types.js", "readThresholds(")]
    [InlineData("media/upload.js", "writeThresholds(")]
    public void Every_geo_endpoint_has_a_k6_script_with_shared_thresholds(string file, string thresholds)
    {
        var text = RepoFiles.Read($"perf/k6/{file}");
        text.ShouldContain("from '../lib/thresholds.js'");
        text.ShouldContain("from '../lib/config.js'");
        text.ShouldContain(thresholds);
    }

    [Fact]
    public void The_public_storage_endpoint_is_a_documented_setting()
        => RepoFiles.Read(".env.example").ShouldContain("Storage__PublicEndpoint=");
}

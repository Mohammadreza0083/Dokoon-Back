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
}

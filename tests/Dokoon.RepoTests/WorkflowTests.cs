using YamlDotNet.RepresentationModel;

namespace Dokoon.RepoTests;

public sealed class WorkflowTests
{
    private static YamlMappingNode Jobs(string file) => (YamlMappingNode)RepoFiles.Yaml($".github/workflows/{file}")["jobs"];
    private static IEnumerable<string> AllWorkflowTexts() =>
        Directory.GetFiles(Path.Combine(RepoFiles.Root, ".github/workflows"), "*.yml").Select(File.ReadAllText);

    [Fact]
    public void Ci_has_all_required_jobs()
        => Jobs("ci.yml").Children.Keys.Select(k => k.ToString())
            .ShouldBe(["hygiene", "build", "test", "contracts", "secrets", "vulnerable-packages", "image"], ignoreOrder: true);

    [Fact]
    public void Ci_finds_test_projects_at_any_depth_so_module_tests_are_not_skipped()
    {
        var ci = RepoFiles.Read(".github/workflows/ci.yml");
        ci.ShouldNotContain("tests/*/*.csproj");
        ci.ShouldContain("scripts/test-projects.sh");

        var script = RepoFiles.Read("scripts/test-projects.sh");
        script.ShouldContain("IsTestProject");
        script.ShouldNotMatch(@"tests/\*");

        // The marker the script looks for is on the module test projects, however deep they are.
        var marked = Directory.GetFiles(Path.Combine(RepoFiles.Root, "tests"), "*.csproj", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f).Contains("<IsTestProject>true</IsTestProject>", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ToArray();
        marked.ShouldContain("Dokoon.Modules.Identity.Tests.csproj");
        marked.ShouldContain("Dokoon.Modules.Identity.IntegrationTests.csproj");
    }

    [Fact]
    public void Ci_fetches_the_public_contracts_with_the_workflow_token_when_no_secret_is_set()
        => RepoFiles.Read(".github/workflows/ci.yml").ShouldContain("secrets.CONTRACTS_READ_TOKEN || github.token");

    [Fact]
    public void Ci_runs_on_pull_requests_and_main()
    {
        var on = (YamlMappingNode)RepoFiles.Yaml(".github/workflows/ci.yml")["on"];
        on.Children.Keys.Select(k => k.ToString()).ShouldContain("pull_request");
        on.Children.Keys.Select(k => k.ToString()).ShouldContain("push");
    }

    [Fact]
    public void Secret_scan_checks_out_full_history()
        => RepoFiles.Read(".github/workflows/ci.yml").ShouldMatch(@"(?s)secrets:.*fetch-depth:\s*0");

    [Fact]
    public void Every_action_is_pinned_to_a_commit_sha()
    {
        foreach (var text in AllWorkflowTexts())
            foreach (var line in text.Split('\n').Where(l => l.TrimStart().StartsWith("uses:") || l.TrimStart().StartsWith("- uses:")))
                line.ShouldMatch(@"uses:\s*[\w.-]+/[\w./-]+@[0-9a-f]{40}", line);
    }

    [Fact]
    public void Workflows_default_to_read_only_token_and_avoid_pull_request_target()
    {
        foreach (var text in AllWorkflowTexts())
        {
            text.ShouldMatch(@"(?m)^permissions:\s*\n\s+contents:\s*read");
            text.ShouldNotContain("pull_request_target");
        }
    }

    [Fact]
    public void Production_deploy_is_gated_by_environment_and_runs_in_iran()
    {
        var jobs = Jobs("deploy.yml");
        var prod = (YamlMappingNode)jobs["production"];
        prod["environment"].ToString().ShouldBe("production");
        RepoFiles.Read(".github/workflows/deploy.yml").ShouldContain("workflow_dispatch");
        ((YamlSequenceNode)((YamlMappingNode)jobs["staging"])["runs-on"]).Select(n => n.ToString()).ShouldBe(["self-hosted", "iran", "staging"]);
    }

    [Fact]
    public void Image_is_pushed_only_from_main()
        => RepoFiles.Read(".github/workflows/ci.yml").ShouldMatch(@"push:\s*\$\{\{\s*github\.ref\s*==\s*'refs/heads/main'\s*\}\}");

    [Fact]
    public void Self_hosted_runner_is_documented()
        => File.Exists(Path.Combine(RepoFiles.Root, "docs/ci-self-hosted-runner.md")).ShouldBeTrue();
}

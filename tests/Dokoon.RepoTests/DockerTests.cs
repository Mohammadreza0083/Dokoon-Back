using YamlDotNet.RepresentationModel;

namespace Dokoon.RepoTests;

public sealed class DockerTests
{
    private static readonly string Dockerfile = RepoFiles.Read("Dockerfile");
    private static YamlMappingNode Services => (YamlMappingNode)RepoFiles.Yaml("deploy/docker-compose.yml")["services"];

    [Fact]
    public void Dockerfile_is_multi_stage_with_chiseled_runtime()
    {
        var froms = Dockerfile.Split('\n').Where(l => l.TrimStart().StartsWith("FROM ", StringComparison.OrdinalIgnoreCase)).ToArray();
        froms.Length.ShouldBeGreaterThanOrEqualTo(2);
        froms[^1].ShouldContain("chiseled");
        froms.ShouldAllBe(l => !l.Contains(":latest"));
    }

    [Fact]
    public void Dockerfile_runs_as_non_root_and_has_no_secret_build_args()
    {
        Dockerfile.ShouldMatch(@"(?m)^USER\s+(app|\$APP_UID|1654)\s*$");
        Dockerfile.ShouldNotMatch(@"(?im)^(ARG|ENV)\s+\S*(PASSWORD|SECRET|TOKEN|KEY)\S*");
    }

    [Fact]
    public void Compose_has_all_services()
        => Services.Children.Keys.Select(k => k.ToString())
            .ShouldBe(["api", "postgis", "redis", "storage", "loki", "grafana"], ignoreOrder: true);

    [Theory]
    [InlineData("postgis")]
    [InlineData("redis")]
    public void Data_stores_do_not_publish_ports(string service)
        => ((YamlMappingNode)Services[service]).Children.ContainsKey("ports").ShouldBeFalse();

    [Fact]
    public void Images_are_pinned()
    {
        foreach (var (_, svc) in Services.Children)
            if (((YamlMappingNode)svc).Children.TryGetValue("image", out var image))
                // A version tag, optionally locked to a digest.
                image.ToString().ShouldMatch(@"^[^:@]+:[0-9][^:@]*(@sha256:[0-9a-f]{64})?$", $"unpinned image {image}");
    }

    [Fact]
    // The lookbehind skips names inside an interpolation such as ${REDIS_PASSWORD:?}.
    public void Compose_takes_secrets_from_env_file_only()
        => RepoFiles.Read("deploy/docker-compose.yml").ShouldNotMatch(@"(?i)(?<!\$\{\w*)(PASSWORD|SECRET)\s*[:=]\s*(?!\$\{)[^\s]+");

    [Fact]
    public void Object_storage_refuses_to_start_without_credentials()
    {
        var compose = RepoFiles.Read("deploy/docker-compose.yml");
        compose.ShouldContain("-s3.config=");
        compose.ShouldContain("${Storage__AccessKey:?}");
        compose.ShouldContain("${Storage__SecretKey:?}");
    }

    [Fact]
    public void Postgis_runs_role_init_scripts()
        => RepoFiles.Read("deploy/docker-compose.yml").ShouldContain("./db/init:/docker-entrypoint-initdb.d");
}

using System.Text.RegularExpressions;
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

    [Theory]
    [InlineData("PlatformDbContext", "efbundle-platform", "src/BuildingBlocks/Dokoon.BuildingBlocks.Infrastructure")]
    [InlineData("IdentityDbContext", "efbundle-identity", "src/Modules/Identity/Dokoon.Modules.Identity.Infrastructure")]
    [InlineData("GeoDbContext", "efbundle-geo", "src/Modules/Geo/Dokoon.Modules.Geo.Infrastructure")]
    [InlineData("ContentDbContext", "efbundle-content", "src/Modules/Content/Dokoon.Modules.Content.Infrastructure")]
    [InlineData("MediaDbContext", "efbundle-media", "src/Modules/Media/Dokoon.Modules.Media.Infrastructure")]
    [InlineData("CustomersDbContext", "efbundle-customers", "src/Modules/Customers/Dokoon.Modules.Customers.Infrastructure")]
    [InlineData("OnboardingDbContext", "efbundle-onboarding", "src/Modules/Onboarding/Dokoon.Modules.Onboarding.Infrastructure")]
    [InlineData("PromotionsDbContext", "efbundle-promotions", "src/Modules/Promotions/Dokoon.Modules.Promotions.Infrastructure")]
    [InlineData("ReviewsDbContext", "efbundle-reviews", "src/Modules/Reviews/Dokoon.Modules.Reviews.Infrastructure")]
    [InlineData("NotificationsDbContext", "efbundle-notifications", "src/Modules/Notifications/Dokoon.Modules.Notifications.Infrastructure")]
    [InlineData("PaymentsDbContext", "efbundle-payments", "src/Modules/Payments/Dokoon.Modules.Payments.Infrastructure")]
    [InlineData("OrderingDbContext", "efbundle-ordering", "src/Modules/Ordering/Dokoon.Modules.Ordering.Infrastructure")]
    [InlineData("DispatchDbContext", "efbundle-dispatch", "src/Modules/Dispatch/Dokoon.Modules.Dispatch.Infrastructure")]
    public void Every_module_context_gets_a_migration_bundle_that_the_migrations_image_runs(string context, string bundle, string project)
    {
        // One "bundle <project> <startup> <context> <output>" line per context, copied and run by the migrations image.
        Dockerfile.ShouldMatch($@"(?m)^\s*&& bundle {Regex.Escape(project)} \S+ {context} {bundle}\s*(\\)?\s*$");
        Dockerfile.ShouldContain($"/out/{bundle}");
        Dockerfile.ShouldMatch($@"ENTRYPOINT .*/app/{bundle}\b");
    }

    [Theory]
    [InlineData("Identity__FixedOtpCode")]
    [InlineData("Identity__SmsProvider")]
    [InlineData("Identity__TokenHashKey")]
    [InlineData("Identity__SmsFallbackProvider")]
    [InlineData("Identity__Kavenegar__ApiKey")]
    [InlineData("Identity__Kavenegar__Template")]
    [InlineData("Identity__SmsIr__ApiKey")]
    [InlineData("Identity__SmsIr__TemplateId")]
    [InlineData("Admin__BootstrapPhone")]
    [InlineData("Admin__BootstrapPassword")]
    [InlineData("Customers__PushTokenHashKey")]
    public void Identity_settings_are_declared_in_env_example_and_compose(string key)
    {
        RepoFiles.Read(".env.example").ShouldContain(key + "=");
        RepoFiles.Read("deploy/docker-compose.yml").ShouldContain(key + ":");
    }

    [Fact]
    public void The_token_hash_key_is_required_by_compose_generated_for_ci_and_set_for_the_openapi_export()
    {
        RepoFiles.Read("deploy/docker-compose.yml").ShouldContain("Identity__TokenHashKey: ${Identity__TokenHashKey:?}");
        RepoFiles.Read("scripts/ci-env.sh").ShouldContain("Identity__TokenHashKey");
        RepoFiles.Read(".github/workflows/ci.yml").ShouldContain("Identity__TokenHashKey=");
        RepoFiles.Read(".env.example").ShouldMatch(@"(?m)^Identity__TokenHashKey=CHANGE_ME\s*$");
    }

    [Fact]
    public void Every_env_example_placeholder_has_an_explicit_ci_mapping()
    {
        var template = RepoFiles.Read(".env.example");
        var script = RepoFiles.Read("scripts/ci-env.sh");
        foreach (Match placeholder in Regex.Matches(template, @"(?m)^([A-Za-z][A-Za-z0-9_]*)=CHANGE_ME\r?$"))
        {
            var key = placeholder.Groups[1].Value;
            script.ShouldContain($@"v[""{key}""] = ");
        }
    }

    [Theory]
    [InlineData("Notifications__Fcm__ServiceAccountJson")]
    [InlineData("Notifications__WebPush__PrivateKey")]
    [InlineData("Notifications__WebPush__PublicKey")]
    public void Push_credentials_are_placeholders_in_the_template_and_empty_in_ci(string key)
    {
        RepoFiles.Read(".env.example").ShouldMatch($@"(?m)^{Regex.Escape(key)}=CHANGE_ME\r?$");
        RepoFiles.Read("scripts/ci-env.sh").ShouldContain($@"v[""{key}""] = """"");
    }

    [Theory]
    [InlineData("Payments__CallbackBaseUrl")]
    [InlineData("Payments__ReturnUrl")]
    [InlineData("Payments__DebtWebReturnUrl")]
    [InlineData("Payments__DebtAndroidReturnUrl")]
    [InlineData("Payments__AllowedReturnUrls__0")]
    [InlineData("Payments__AllowedReturnUrls__1")]
    [InlineData("Payments__AllowedReturnUrls__2")]
    [InlineData("Payments__Gateways__Zibal__Merchant")]
    [InlineData("Payments__Gateways__Zarinpal__MerchantId")]
    [InlineData("Notifications__Fcm__ProjectId")]
    [InlineData("Notifications__Fcm__ServiceAccountJson")]
    [InlineData("Notifications__WebPush__Subject")]
    [InlineData("Notifications__WebPush__PublicKey")]
    [InlineData("Notifications__WebPush__PrivateKey")]
    public void Payment_and_push_settings_reach_the_api_and_stay_optional(string key)
    {
        RepoFiles.Read(".env.example").ShouldMatch($@"(?m)^(# )?{Regex.Escape(key)}=");
        var environment = (YamlMappingNode)Services["api"]["environment"];
        environment.Children.TryGetValue(key, out var value).ShouldBeTrue($"{key} never reaches the api container");
        value!.ToString().ShouldBe($"${{{key}:-}}");
    }

    [Fact]
    public void The_image_build_runs_the_media_self_test_inside_the_runtime_image()
    {
        // E3 T6: SkiaSharp's native library must load in the chiseled image; only running it there proves it.
        RepoFiles.Read(".github/workflows/ci.yml").ShouldContain("--self-test-media");
        RepoFiles.Read("scripts/pre-pr.sh").ShouldContain("--self-test-media");
        RepoFiles.Read("src/Modules/Media/Dokoon.Modules.Media.Infrastructure/Dokoon.Modules.Media.Infrastructure.csproj")
            .ShouldContain("SkiaSharp.NativeAssets.Linux.NoDependencies");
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

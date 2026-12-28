using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Dokoon.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using YamlDotNet.Serialization;

namespace Dokoon.ContractTests;

public sealed partial class AdminDraftContractTests
{
    public static bool RequireAllAdminRoutes => Environment.GetEnvironmentVariable("DOKOON_STRICT_ADMIN_CONTRACT") == "1";

    [Fact(SkipUnless = nameof(RequireAllAdminRoutes), Skip = "Set DOKOON_STRICT_ADMIN_CONTRACT=1 to verify the complete admin API route surface.")]
    public void Integrated_api_registers_every_browser_admin_operation()
    {
        using var factory = new DokoonApiFactory();
        using var api = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            // Route registration does not depend on jobs or external services.
            var workers = services.Where(registration => registration.ServiceType == typeof(IHostedService) &&
                (registration.ImplementationType ?? registration.ImplementationFactory?.Method.ReturnType)?.Namespace
                    ?.StartsWith("Dokoon.", StringComparison.Ordinal) == true).ToArray();
            foreach (var worker in workers)
            {
                services.Remove(worker);
            }
        }));
        using var client = api.CreateClient();
        var routes = api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .SelectMany(endpoint => (endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])
                .Select(method => NormalizeRoute(method, endpoint.RoutePattern.RawText ?? string.Empty)))
            .ToHashSet(StringComparer.Ordinal);
        var expected = Load(Path.Combine(RepoRoot(), "contracts", "admin.yaml"))["paths"]!.AsObject()
            .SelectMany(path => path.Value!.AsObject()
                .Where(operation => operation.Key is "get" or "put" or "post" or "delete" or "options" or "head" or "patch" or "trace")
                .Select(operation => (Name: $"{operation.Key.ToUpperInvariant()} {path.Key}",
                    Match: NormalizeRoute(operation.Key, $"/v1{path.Key}"))))
            .ToArray();
        var missing = expected.Where(operation => !routes.Contains(operation.Match)).Select(operation => operation.Name).ToArray();
        missing.ShouldBeEmpty($"Registered {expected.Length - missing.Length}/{expected.Length} browser admin operations. Missing: {string.Join(", ", missing)}");
    }

    private static string NormalizeRoute(string method, string path)
        => $"{method.ToUpperInvariant()} /{RouteParameter().Replace(path.Trim('/'), "{}")}";

    [GeneratedRegex("\\{[^}]+\\}")]
    private static partial Regex RouteParameter();

    [Theory]
    [InlineData("Frontend", "contracts/admin.yaml")]
    [InlineData("Supplement", "docs/contracts/dokoon-admin-additions.draft.yaml")]
    [InlineData("Legacy payments", "docs/contracts/dokoon-admin-payments.draft.yaml")]
    public void Admin_operation_matrix_matches_the_versioned_contracts(string source, string contract)
    {
        var root = RepoRoot();
        var matrix = File.ReadLines(Path.Combine(root, "docs", "contracts", "dokoon-admin-operation-matrix.md"))
            .Select(line => line.Split('|', StringSplitOptions.TrimEntries))
            .Where(row => row.Length == 9 && row[1] == source)
            .ToDictionary(row => row[2].Trim('`'), row => row[3..8], StringComparer.Ordinal);

        var expected = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (path, definition) in Load(Path.Combine(root, contract))["paths"]!.AsObject())
        {
            foreach (var (method, operation) in definition!.AsObject())
            {
                if (method is not ("get" or "put" or "post" or "delete" or "options" or "head" or "patch" or "trace"))
                    continue;

                var key = $"{method.ToUpperInvariant()} {path}";
                expected.Add(key);
                matrix.ContainsKey(key).ShouldBeTrue(key);
                var fields = matrix[key];
                fields[0].ShouldStartWith("KAN-");
                fields[1].ShouldNotBeNullOrWhiteSpace(key);
                fields[2].ShouldNotBeNullOrWhiteSpace(key);
                var responses = operation!["responses"]!.AsObject().Select(response => response.Key);
                fields[3].Trim('`').Split(',').ShouldBe(responses.Order(StringComparer.Ordinal).ToArray(), key);
                fields[4].ShouldNotBeNullOrWhiteSpace(key);
            }
        }

        matrix.Keys.Order(StringComparer.Ordinal).ShouldBe(expected.Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void Supplemental_admin_operations_require_explicit_permission_and_document_security_errors()
    {
        var draft = Load();
        draft["openapi"]!.GetValue<string>().ShouldBe("3.1.0");
        var paths = draft["paths"]!.AsObject();
        paths.Count.ShouldBeGreaterThanOrEqualTo(15);
        foreach (var (path, definition) in paths)
        {
            path.StartsWith("/admin/", StringComparison.Ordinal).ShouldBeTrue(path);
            foreach (var (method, operation) in definition!.AsObject())
            {
                if (method == "parameters")
                    continue;

                var id = operation!["operationId"]!.GetValue<string>();
                operation["x-permission"]!.GetValue<string>().ShouldNotBeNullOrWhiteSpace(id);
                var security = operation["security"]!.AsArray().Single()!.AsObject();
                security.ContainsKey("adminSession").ShouldBeTrue(id);
                security.ContainsKey("csrf").ShouldBe(method != "get", id);
                var responses = operation["responses"]!.AsObject();
                foreach (var status in new[] { "401", "403", "429" })
                    responses.ContainsKey(status).ShouldBeTrue(id);
            }
        }
    }

    [Fact]
    public void Supplemental_admin_contract_uses_resolvable_local_references()
    {
        var draft = Load();
        CheckReferences(draft, draft);
    }

    private static void CheckReferences(JsonNode? node, JsonObject draft)
    {
        if (node is JsonObject obj)
        {
            if (obj["$ref"] is JsonValue reference)
            {
                var pointer = reference.GetValue<string>();
                pointer.StartsWith("#/", StringComparison.Ordinal).ShouldBeTrue(pointer);
                JsonNode? resolved = draft;
                foreach (var segment in pointer[2..].Split('/'))
                    resolved = resolved?[segment];

                resolved.ShouldNotBeNull(pointer);
            }

            foreach (var (_, child) in obj)
                CheckReferences(child, draft);
        }
        else if (node is JsonArray array)
        {
            foreach (var child in array)
                CheckReferences(child, draft);
        }
    }

    private static JsonObject Load() => Load(Path.Combine(RepoRoot(), "docs", "contracts", "dokoon-admin-additions.draft.yaml"));

    private static string RepoRoot()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Dokoon.slnx")))
            root = root.Parent;

        return root?.FullName ?? throw new DirectoryNotFoundException("Dokoon.slnx not found");
    }

    private static JsonObject Load(string path)
    {
        using var reader = File.OpenText(path);
        var yaml = new DeserializerBuilder().WithDuplicateKeyChecking().WithAttemptingUnquotedStringTypeDeserialization()
            .Build().Deserialize<object>(reader);
        var json = new SerializerBuilder().JsonCompatible().Build().Serialize(yaml);
        return JsonNode.Parse(json).ShouldNotBeNull().AsObject();
    }
}

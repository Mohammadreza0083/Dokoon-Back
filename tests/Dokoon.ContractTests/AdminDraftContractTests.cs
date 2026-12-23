using System.Text.Json.Nodes;
using YamlDotNet.Serialization;

namespace Dokoon.ContractTests;

public sealed class AdminDraftContractTests
{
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

    private static JsonObject Load()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Dokoon.slnx")))
            root = root.Parent;

        var directory = root?.FullName ?? throw new DirectoryNotFoundException("Dokoon.slnx not found");
        var path = Path.Combine(directory, "docs", "contracts", "dokoon-admin-additions.draft.yaml");
        using var reader = File.OpenText(path);
        var yaml = new DeserializerBuilder().WithDuplicateKeyChecking().WithAttemptingUnquotedStringTypeDeserialization()
            .Build().Deserialize<object>(reader);
        var json = new SerializerBuilder().JsonCompatible().Build().Serialize(yaml);
        return JsonNode.Parse(json).ShouldNotBeNull().AsObject();
    }
}

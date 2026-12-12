using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Dokoon.ContractTests;

/// <summary>One OpenAPI 3.1 contract; its component schemas are plain JSON Schema 2020-12.</summary>
public sealed class ContractDocument
{
    private const string OpenApiRef = "#/components/schemas/";
    private readonly JsonObject _schemas;

    private readonly JsonObject _paths;

    private ContractDocument(JsonObject schemas, JsonObject paths)
    {
        _schemas = schemas;
        _paths = paths;
    }

    public static ContractDocument Load(string name)
    {
        var path = Path.Combine(RepoRoot(), "contracts", name + ".yaml");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Contract '{name}' is missing: run scripts/fetch-contracts.sh", path);
        }

        var yaml = new YamlStream();
        yaml.Load(new StringReader(File.ReadAllText(path)));
        var document = ToJson(yaml.Documents[0].RootNode)!.AsObject();
        var schemas = document["components"]!["schemas"]!.AsObject();
        StripAnnotations(schemas, isPropertyMap: true);
        return new ContractDocument(schemas, document["paths"]!.AsObject());
    }

    /// <summary>OpenAPI 3.0 "nullable: true" is "type: [t, null]" in JSON Schema 2020-12.</summary>
    private static void TranslateNullable(JsonObject schema)
    {
        if (schema["nullable"] is not JsonValue nullable)
        {
            return;
        }

        schema.Remove("nullable");
        if (nullable.GetValueKind() == JsonValueKind.True && schema["type"] is JsonValue type)
        {
            schema["type"] = new JsonArray(JsonValue.Create(type.GetValue<string>()), JsonValue.Create("null"));
        }
    }

    /// <summary>
    /// Removes the OpenAPI-only "example" annotation, which the strict JSON Schema 2020-12 dialect refuses.
    /// It never affects validation. Keys of a "properties" map are property names, not keywords, and stay.
    /// </summary>
    private static void StripAnnotations(JsonNode? node, bool isPropertyMap = false)
    {
        switch (node)
        {
            case JsonObject obj:
                if (!isPropertyMap)
                {
                    obj.Remove("example");
                    TranslateNullable(obj);
                }

                foreach (var (key, child) in obj.ToList())
                {
                    StripAnnotations(child, isPropertyMap: !isPropertyMap && key == "properties");
                }

                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    StripAnnotations(item);
                }

                break;
        }
    }

    public EvaluationResults Validate(string schemaName, JsonNode instance)
    {
        if (!_schemas.ContainsKey(schemaName))
        {
            throw new ArgumentException($"The contract has no schema '{schemaName}'.", nameof(schemaName));
        }

        var definitions = _schemas.ToJsonString().Replace(OpenApiRef, "#/$defs/", StringComparison.Ordinal);
        var wrapper = new JsonObject
        {
            ["$id"] = $"https://contracts.dokoon.test/{Guid.NewGuid():N}",
            ["$ref"] = "#/$defs/" + schemaName,
            ["$defs"] = JsonNode.Parse(definitions),
        };

        var schema = JsonSchema.FromText(wrapper.ToJsonString(), IsolatedBuild());
        using var element = JsonDocument.Parse(instance.ToJsonString());
        return schema.Evaluate(element.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
    }

    /// <summary>
    /// Each build gets its own schema registry. The shared global registry is not safe when contract
    /// tests build schemas in parallel, and a lost registration fails "$ref" resolution at random.
    /// </summary>
    private static BuildOptions IsolatedBuild() => new() { SchemaRegistry = new SchemaRegistry() };

    public EvaluationResults ValidateResponse(string path, string verb, string status, JsonNode instance)
    {
        var response = _paths[path]?[verb]?["responses"]?[status]?["content"]?["application/json"]?["schema"]
            ?? throw new ArgumentException($"The contract has no JSON response for {verb} {path} ({status}).", nameof(path));
        var normalized = response.DeepClone();
        StripAnnotations(normalized);
        var schema = normalized.AsObject();
        schema["$defs"] = _schemas.DeepClone();
        var json = schema.ToJsonString().Replace(OpenApiRef, "#/$defs/", StringComparison.Ordinal);
        using var element = JsonDocument.Parse(instance.ToJsonString());
        return JsonSchema.FromText(json, IsolatedBuild()).Evaluate(element.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
    }

    private static JsonNode? ToJson(YamlNode node) => node switch
    {
        YamlMappingNode map => new JsonObject(map.Children.Select(
            c => KeyValuePair.Create(((YamlScalarNode)c.Key).Value!, ToJson(c.Value)))),
        YamlSequenceNode sequence => new JsonArray(sequence.Children.Select(ToJson).ToArray()),
        YamlScalarNode scalar => Scalar(scalar),
        _ => throw new NotSupportedException($"Unsupported YAML node {node.NodeType}"),
    };

    private static JsonNode? Scalar(YamlScalarNode scalar)
    {
        var text = scalar.Value ?? string.Empty;
        if (scalar.Style != ScalarStyle.Plain)
        {
            return JsonValue.Create(text);
        }

        return text switch
        {
            "" or "~" or "null" => null,
            "true" => JsonValue.Create(true),
            "false" => JsonValue.Create(false),
            _ when long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var i) => JsonValue.Create(i),
            _ when decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => JsonValue.Create(d),
            _ => JsonValue.Create(text),
        };
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Dokoon.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Dokoon.slnx not found");
    }
}

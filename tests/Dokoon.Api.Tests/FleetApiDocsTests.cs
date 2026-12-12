using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.Tests.Infrastructure;
using YamlDotNet.RepresentationModel;

namespace Dokoon.Api.Tests;

public sealed class FleetApiDocsTests
{
    [Fact]
    public async Task Every_draft_fleet_operation_is_in_the_generated_openapi_document()
    {
        var ct = TestContext.Current.CancellationToken;
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Dokoon.slnx")))
            root = root.Parent ?? throw new DirectoryNotFoundException("Dokoon.slnx not found.");

        using var reader = File.OpenText(Path.Combine(root.FullName, "docs", "contracts", "dokoon-fleet-openapi.draft.yaml"));
        var draft = new YamlStream();
        draft.Load(reader);
        var paths = (YamlMappingNode)((YamlMappingNode)draft.Documents.Single().RootNode)["paths"];

        using var factory = new DokoonApiFactory("Development");
        using var client = factory.Https();
        var api = (await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json", ct)).GetProperty("paths");

        api.EnumerateObject().Where(path => path.Name.StartsWith("/f/", StringComparison.Ordinal)).Select(path => path.Name)
            .ShouldBe(paths.Children.Keys.Select(path => path.ToString()), ignoreOrder: true);
        foreach (var (path, operations) in paths.Children)
        {
            var actual = api.GetProperty(path.ToString());
            foreach (var verb in ((YamlMappingNode)operations).Children.Keys.Select(node => node.ToString()).Where(method => method != "parameters"))
                actual.TryGetProperty(verb, out _).ShouldBeTrue($"{verb} {path}");
        }
    }
}

namespace Dokoon.ArchitectureTests;

/// <summary>A module may reference another module only through its Contracts assembly.</summary>
internal static class ModuleReferenceRule
{
    private const string Prefix = "Dokoon.Modules.";

    public static IEnumerable<string> Violations(IEnumerable<(string Assembly, string[] References)> graph)
        => from node in graph
           where node.Assembly.StartsWith(Prefix, StringComparison.Ordinal)
           from reference in node.References
           where reference.StartsWith(Prefix, StringComparison.Ordinal)
           where Module(reference) != Module(node.Assembly) && !reference.EndsWith(".Contracts", StringComparison.Ordinal)
           select $"{node.Assembly} -> {reference}";

    private static string Module(string assembly) => assembly[Prefix.Length..].Split('.')[0];
}

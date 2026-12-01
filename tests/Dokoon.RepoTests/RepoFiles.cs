using YamlDotNet.RepresentationModel;

namespace Dokoon.RepoTests;

public static class RepoFiles
{
    public static string Root { get; } = FindRoot();
    public static string Read(string rel) => File.ReadAllText(Path.Combine(Root, rel));
    public static YamlMappingNode Yaml(string rel)
    {
        var s = new YamlStream();
        s.Load(new StringReader(Read(rel)));
        return (YamlMappingNode)s.Documents[0].RootNode;
    }
    private static string FindRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "Dokoon.slnx"))) d = d.Parent;
        return d?.FullName ?? throw new DirectoryNotFoundException("Dokoon.slnx not found");
    }
}

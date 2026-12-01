using System.Reflection;

namespace Dokoon.ArchitectureTests;

internal static class ArchitectureScope
{
    private const string Prefix = "Dokoon.Modules.";

    public static IReadOnlyList<Assembly> ModuleAssemblies()
        => Directory.GetFiles(AppContext.BaseDirectory, Prefix + "*.dll")
            .Select(path => Assembly.Load(AssemblyName.GetAssemblyName(path)))
            .ToArray();

    public static string ModuleName(Assembly assembly) => assembly.GetName().Name![Prefix.Length..].Split('.')[0];
}

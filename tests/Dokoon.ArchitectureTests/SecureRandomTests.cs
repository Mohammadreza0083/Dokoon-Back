using System.Reflection;
using NetArchTest.Rules;

namespace Dokoon.ArchitectureTests;

/// <summary>
/// Project rule: OTP codes, tokens, referral codes and every other secret come from
/// RandomNumberGenerator. System.Random is predictable, so production code never uses it.
/// </summary>
public sealed class SecureRandomTests
{
    private static IEnumerable<Assembly> ProductionAssemblies()
        => Directory.GetFiles(AppContext.BaseDirectory, "Dokoon.*.dll")
            .Select(path => Assembly.Load(AssemblyName.GetAssemblyName(path)))
            .Where(a => !a.GetName().Name!.Contains(".Tests", StringComparison.Ordinal)
                        && !a.GetName().Name!.Contains("Sample", StringComparison.Ordinal)
                        && !a.GetName().Name!.Contains("ArchitectureTests", StringComparison.Ordinal));

    [Fact]
    public void Production_code_never_depends_on_System_Random()
    {
        var offenders = ProductionAssemblies()
            .SelectMany(a => Types.InAssembly(a).Should().NotHaveDependencyOn("System.Random").GetResult().FailingTypeNames ?? [])
            .ToArray();

        offenders.ShouldBeEmpty();
    }

    [Fact]
    public void The_rule_sees_the_identity_module()
        => ProductionAssemblies().Select(a => a.GetName().Name).ShouldContain("Dokoon.Modules.Identity.Infrastructure");
}

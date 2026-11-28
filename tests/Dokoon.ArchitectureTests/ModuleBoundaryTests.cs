using System.Reflection;
using NetArchTest.Rules;

namespace Dokoon.ArchitectureTests;

public sealed class ModuleBoundaryTests
{
    private static readonly string[] Frameworks = ["Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "Npgsql", "StackExchange.Redis"];

    [Fact]
    public void Module_assemblies_are_discovered()
        => ArchitectureScope.ModuleAssemblies().Select(a => a.GetName().Name)
            .ShouldContain("Dokoon.Modules.Sample.Domain");

    [Fact]
    public void SharedKernel_depends_on_nothing_of_ours_or_frameworks()
    {
        var result = Types.InAssembly(typeof(Dokoon.SharedKernel.Error).Assembly).ShouldNot()
            .HaveDependencyOnAny(["Dokoon.BuildingBlocks", "Dokoon.Modules", "Mediator", "FluentValidation", .. Frameworks])
            .GetResult();
        result.IsSuccessful.ShouldBeTrue(string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void Domain_layers_do_not_depend_on_application_infrastructure_or_frameworks()
    {
        foreach (var asm in ArchitectureScope.ModuleAssemblies().Where(a => a.GetName().Name!.EndsWith(".Domain")))
        {
            var module = ArchitectureScope.ModuleName(asm);
            var result = Types.InAssembly(asm).ShouldNot().HaveDependencyOnAny(
                [$"Dokoon.Modules.{module}.Application", $"Dokoon.Modules.{module}.Infrastructure",
                 $"Dokoon.Modules.{module}.Endpoints", "Dokoon.BuildingBlocks", "Mediator", .. Frameworks]).GetResult();
            result.IsSuccessful.ShouldBeTrue($"{asm.GetName().Name}: {string.Join(", ", result.FailingTypeNames ?? [])}");
        }
    }

    [Fact]
    public void Application_layers_do_not_depend_on_infrastructure_endpoints_or_frameworks()
    {
        foreach (var asm in ArchitectureScope.ModuleAssemblies().Where(a => a.GetName().Name!.EndsWith(".Application")))
        {
            var module = ArchitectureScope.ModuleName(asm);
            var result = Types.InAssembly(asm).ShouldNot().HaveDependencyOnAny(
                [$"Dokoon.Modules.{module}.Infrastructure", $"Dokoon.Modules.{module}.Endpoints",
                 "Dokoon.BuildingBlocks.Infrastructure", "Dokoon.BuildingBlocks.Web", .. Frameworks]).GetResult();
            result.IsSuccessful.ShouldBeTrue($"{asm.GetName().Name}: {string.Join(", ", result.FailingTypeNames ?? [])}");
        }
    }

    [Fact]
    public void Modules_reference_only_contracts_of_other_modules()
    {
        var graph = ArchitectureScope.ModuleAssemblies()
            .Select(a => (a.GetName().Name!, a.GetReferencedAssemblies().Select(r => r.Name!).ToArray()));
        ModuleReferenceRule.Violations(graph).ShouldBeEmpty();
    }

    [Fact]
    public void Reference_rule_detects_a_cross_module_reference()
    {
        var graph = new[]
        {
            ("Dokoon.Modules.Ordering.Application", new[] { "Dokoon.Modules.Catalog.Contracts" }),
            ("Dokoon.Modules.Ordering.Infrastructure", new[] { "Dokoon.Modules.Catalog.Domain" }),
        };
        ModuleReferenceRule.Violations(graph)
            .ShouldBe(["Dokoon.Modules.Ordering.Infrastructure -> Dokoon.Modules.Catalog.Domain"]);
    }
}

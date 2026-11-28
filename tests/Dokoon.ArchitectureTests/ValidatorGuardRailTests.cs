using FluentValidation;
using Mediator;

namespace Dokoon.ArchitectureTests;

public sealed record UnvalidatedFixtureCommand(string Value) : ICommand<Dokoon.SharedKernel.Result>;
public sealed record ParameterlessFixtureQuery : IQuery<Dokoon.SharedKernel.Result>;

public sealed class ValidatorGuardRailTests
{
    [Fact]
    public void Every_module_request_with_input_has_a_validator()
    {
        var missing = ArchitectureScope.ModuleAssemblies()
            .Where(a => a.GetName().Name!.EndsWith(".Application"))
            .SelectMany(ValidatorGuardRail.MissingValidators);
        missing.ShouldBeEmpty();
    }

    [Fact]
    public void Guard_rail_reports_a_request_without_validator_and_ignores_parameterless_ones()
    {
        var missing = ValidatorGuardRail.MissingValidators(typeof(ValidatorGuardRailTests).Assembly).ToArray();
        missing.ShouldContain(nameof(UnvalidatedFixtureCommand));
        missing.ShouldNotContain(nameof(ParameterlessFixtureQuery));
    }
}

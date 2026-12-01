using Dokoon.BuildingBlocks.Application.Behaviors;
using FluentValidation;
using Mediator;

namespace Dokoon.BuildingBlocks.Application.Tests;

public sealed record PingCommand(string Name) : ICommand<Result<string>>;

public sealed class PingValidator : AbstractValidator<PingCommand>
{
    public PingValidator() => RuleFor(x => x.Name).NotEmpty().MaximumLength(5);
}

public sealed class ValidationBehaviorTests
{
    private static ValueTask<Result<string>> Next(PingCommand _, CancellationToken __) => ValueTask.FromResult(Result<string>.Success("ok"));

    [Fact]
    public async Task Invalid_request_short_circuits_with_validation_error()
    {
        var behavior = new ValidationBehavior<PingCommand, Result<string>>([new PingValidator()]);
        var called = false;

        var result = await behavior.Handle(new PingCommand(""), (m, ct) => { called = true; return Next(m, ct); }, TestContext.Current.CancellationToken);

        called.ShouldBeFalse();
        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("VALIDATION_FAILED");
        var fields = result.Error.Details!["fields"].ShouldBeAssignableTo<IReadOnlyDictionary<string, string[]>>()!;
        fields.Keys.ShouldBe(["name"]);
    }

    [Fact]
    public async Task Valid_request_calls_next()
    {
        var behavior = new ValidationBehavior<PingCommand, Result<string>>([new PingValidator()]);
        var result = await behavior.Handle(new PingCommand("ali"), Next, TestContext.Current.CancellationToken);
        result.Value.ShouldBe("ok");
    }

    [Fact]
    public async Task All_failures_from_all_validators_are_reported()
    {
        var second = new InlineValidator<PingCommand>();
        second.RuleFor(x => x.Name).Must(n => n != "toolong").WithMessage("blocked");
        var behavior = new ValidationBehavior<PingCommand, Result<string>>([new PingValidator(), second]);

        var result = await behavior.Handle(new PingCommand("toolong"), Next, TestContext.Current.CancellationToken);

        var fields = (IReadOnlyDictionary<string, string[]>)result.Error.Details!["fields"]!;
        fields["name"].Length.ShouldBe(2);
    }
}

using Dokoon.Modules.Identity.Contracts;
using FluentValidation;

namespace Dokoon.Modules.Identity.Application.Suspension;

public sealed class SuspendUserCommandValidator : AbstractValidator<SuspendUserCommand>
{
    public SuspendUserCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Reason).Must(r => SuspensionReasons.All.Contains(r));
    }
}

public sealed class ReinstateUserCommandValidator : AbstractValidator<ReinstateUserCommand>
{
    public ReinstateUserCommandValidator() => RuleFor(x => x.UserId).NotEmpty();
}

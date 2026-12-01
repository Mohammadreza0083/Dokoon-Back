using FluentValidation;

namespace Dokoon.Modules.Identity.Application.RevokeSession;

public sealed class RevokeSessionCommandValidator : AbstractValidator<RevokeSessionCommand>
{
    public RevokeSessionCommandValidator() => RuleFor(x => x.SessionId).NotEmpty();
}

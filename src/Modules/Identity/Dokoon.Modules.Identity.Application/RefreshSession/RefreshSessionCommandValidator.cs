using FluentValidation;

namespace Dokoon.Modules.Identity.Application.RefreshSession;

public sealed class RefreshSessionCommandValidator : AbstractValidator<RefreshSessionCommand>
{
    public const int MaxTokenLength = 128;

    public RefreshSessionCommandValidator() => RuleFor(x => x.RefreshToken).NotEmpty().MaximumLength(MaxTokenLength);
}

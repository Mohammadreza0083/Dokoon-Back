using FluentValidation;

namespace Dokoon.Modules.Media.Application.UploadImage;

public sealed class UploadImageCommandValidator : AbstractValidator<UploadImageCommand>
{
    public UploadImageCommandValidator()
    {
        RuleFor(x => x.Purpose).MaximumLength(40);
        RuleFor(x => x.OwnerId).NotEmpty();
        RuleFor(x => x.Content).NotNull();
        RuleFor(x => x.DeclaredLength).GreaterThanOrEqualTo(0);
    }
}

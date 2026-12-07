using Dokoon.Modules.Identity.Domain.Admins;
using FluentValidation;

namespace Dokoon.Modules.Identity.Application.Admins;

public sealed class RequestAdminOtpCommandValidator : AbstractValidator<RequestAdminOtpCommand>
{
    public RequestAdminOtpCommandValidator() => RuleFor(x => x.Phone).NotEmpty().MaximumLength(32);
}

public sealed class AdminSignInCommandValidator : AbstractValidator<AdminSignInCommand>
{
    public AdminSignInCommandValidator()
    {
        RuleFor(x => x.Phone).NotEmpty().MaximumLength(32);
        RuleFor(x => x.Code).NotEmpty().MaximumLength(16);
        RuleFor(x => x.Password).MaximumLength(AdminPasswordPolicy.MaxLength);
    }
}

public sealed class SetAdminPasswordCommandValidator : AbstractValidator<SetAdminPasswordCommand>
{
    public SetAdminPasswordCommandValidator()
    {
        RuleFor(x => x.SetupToken).NotEmpty().MaximumLength(128);
        RuleFor(x => x.NewPassword).NotEmpty().Length(AdminPasswordPolicy.MinLength, AdminPasswordPolicy.MaxLength);
    }
}

public sealed class ChangeAdminPasswordCommandValidator : AbstractValidator<ChangeAdminPasswordCommand>
{
    public ChangeAdminPasswordCommandValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.SessionId).NotEmpty();
        RuleFor(x => x.Code).NotEmpty().MaximumLength(16);
        RuleFor(x => x.CurrentPassword).NotEmpty().MaximumLength(AdminPasswordPolicy.MaxLength);
        RuleFor(x => x.NewPassword).NotEmpty().Length(AdminPasswordPolicy.MinLength, AdminPasswordPolicy.MaxLength)
            .NotEqual(x => x.CurrentPassword);
    }
}

public sealed class CreateAdminCommandValidator : AbstractValidator<CreateAdminCommand>
{
    public CreateAdminCommandValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.Phone).NotEmpty().MaximumLength(32);
        RuleFor(x => x.Permissions).NotNull();
        RuleForEach(x => x.Permissions).Must(p => AdminPermissions.All.Contains(p)).WithMessage("Unknown permission.");
    }
}

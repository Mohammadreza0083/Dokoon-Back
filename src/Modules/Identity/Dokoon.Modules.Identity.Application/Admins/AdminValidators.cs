using System.Text.RegularExpressions;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.SharedKernel;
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

public sealed partial class CreateAdminCommandValidator : AbstractValidator<CreateAdminCommand>
{
    public CreateAdminCommandValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.Name).NotNull().Length(2, 60).Must(name => name is null || !name.Any(char.IsControl));
        RuleFor(x => x.Mobile).NotEmpty().MaximumLength(32)
            .Must(mobile => PhoneNumber.Create(mobile).IsSuccess).WithMessage("Enter a valid mobile number.");
        RuleFor(x => x.Email).NotEmpty().MaximumLength(254).Must(email => email is not null && Email().IsMatch(email))
            .WithMessage("Enter a valid email.");
        RuleFor(x => x.Role).Must(role => role is AdminRoles.Super or AdminRoles.City).WithMessage("Unknown role.");
        RuleFor(x => x.CityId).NotEmpty().When(x => x.Role == AdminRoles.City);
        RuleFor(x => x.CityId).Null().When(x => x.Role == AdminRoles.Super);
        RuleFor(x => x.Reason).NotNull().Length(10, 500);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(AdminPasswordPolicy.MaxLength);
    }

    [GeneratedRegex(@"\A[^\s@]+@[^\s@]+\.[^\s@]+\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex Email();
}

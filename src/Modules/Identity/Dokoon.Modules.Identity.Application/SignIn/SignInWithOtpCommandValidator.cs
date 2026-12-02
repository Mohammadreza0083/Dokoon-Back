using Dokoon.Modules.Identity.Application.RequestOtp;
using Dokoon.Modules.Identity.Application.VerifyOtp;
using FluentValidation;

namespace Dokoon.Modules.Identity.Application.SignIn;

public sealed class SignInWithOtpCommandValidator : AbstractValidator<SignInWithOtpCommand>
{
    public SignInWithOtpCommandValidator()
    {
        RuleFor(x => x.Phone).NotEmpty().MaximumLength(RequestOtpCommandValidator.MaxPhoneLength);
        RuleFor(x => x.Code).Must(OtpDigits.IsValidCode).WithMessage("The code must be exactly 4 digits.");
        RuleFor(x => x.DeviceId).MaximumLength(RequestOtpCommandValidator.MaxDeviceIdLength);
        RuleFor(x => x.App).IsInEnum();
    }
}

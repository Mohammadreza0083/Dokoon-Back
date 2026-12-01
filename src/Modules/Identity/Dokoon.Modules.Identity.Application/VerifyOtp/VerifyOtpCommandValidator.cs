using Dokoon.Modules.Identity.Domain.Otp;
using FluentValidation;

namespace Dokoon.Modules.Identity.Application.VerifyOtp;

public sealed class VerifyOtpCommandValidator : AbstractValidator<VerifyOtpCommand>
{
    public VerifyOtpCommandValidator()
    {
        RuleFor(x => x.Phone).NotEmpty().MaximumLength(Dokoon.Modules.Identity.Application.RequestOtp.RequestOtpCommandValidator.MaxPhoneLength);
        RuleFor(x => x.Code).Must(OtpDigits.IsValidCode).WithMessage($"The code must be exactly {OtpPolicy.CodeLength} digits.");
        RuleFor(x => x.DeviceId).MaximumLength(Dokoon.Modules.Identity.Application.RequestOtp.RequestOtpCommandValidator.MaxDeviceIdLength);
    }
}

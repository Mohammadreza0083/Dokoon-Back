using FluentValidation;

namespace Dokoon.Modules.Identity.Application.RequestOtp;

public sealed class RequestOtpCommandValidator : AbstractValidator<RequestOtpCommand>
{
    public const int MaxPhoneLength = 32;
    public const int MaxClientIpLength = 45;
    public const int MaxDeviceIdLength = 128;

    public RequestOtpCommandValidator()
    {
        RuleFor(x => x.Phone).NotEmpty().MaximumLength(MaxPhoneLength);
        RuleFor(x => x.ClientIp).MaximumLength(MaxClientIpLength);
        RuleFor(x => x.DeviceId).MaximumLength(MaxDeviceIdLength);
    }
}

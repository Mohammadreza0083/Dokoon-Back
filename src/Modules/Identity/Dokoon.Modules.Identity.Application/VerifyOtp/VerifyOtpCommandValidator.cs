using FluentValidation;

namespace Dokoon.Modules.Identity.Application.VerifyOtp;

public sealed class VerifyOtpCommandValidator : AbstractValidator<VerifyOtpCommand>
{
    // B-11: phone required; code exactly OtpPolicy.CodeLength ASCII or Persian/Arabic digits; device id max 128.
}

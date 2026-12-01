using FluentValidation;

namespace Dokoon.Modules.Identity.Application.RequestOtp;

public sealed class RequestOtpCommandValidator : AbstractValidator<RequestOtpCommand>
{
    // B-11: phone required (max 32), client ip max 45, device id max 128.
}

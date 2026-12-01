// B-11 stub: delete this pragma together with the NotImplementedException bodies.
#pragma warning disable CS9113
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Identity.Application.RequestOtp;

public sealed class RequestOtpCommandHandler(
    IOtpChallengeRepository challenges,
    IOtpCodeGenerator generator,
    IOtpHasher hasher,
    ISmsSender sms,
    TimeProvider clock) : ICommandHandler<RequestOtpCommand, Result<OtpRequested>>
{
    public ValueTask<Result<OtpRequested>> Handle(RequestOtpCommand command, CancellationToken cancellationToken)
        => throw new NotImplementedException("B-11");
}

using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Identity.Application.VerifyOtp;

public sealed class VerifyOtpCommandHandler(
    IOtpChallengeRepository challenges,
    IOtpAttemptGate attempts,
    IOtpHasher hasher,
    TimeProvider clock) : ICommandHandler<VerifyOtpCommand, Result<OtpVerified>>
{
    private readonly OtpVerifier _verifier = new(challenges, attempts, hasher, clock);

    public async ValueTask<Result<OtpVerified>> Handle(VerifyOtpCommand command, CancellationToken cancellationToken)
    {
        var phone = await _verifier.VerifyAsync(command.Phone, command.Code, cancellationToken);
        return phone.IsFailure ? phone.Error : new OtpVerified(phone.Value.Value);
    }
}

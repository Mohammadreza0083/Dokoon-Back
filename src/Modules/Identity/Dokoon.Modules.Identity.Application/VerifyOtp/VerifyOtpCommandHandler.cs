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
    public async ValueTask<Result<OtpVerified>> Handle(VerifyOtpCommand command, CancellationToken cancellationToken)
    {
        // A bad phone, no active challenge and a wrong code all answer the same, so nothing is revealed.
        var phone = PhoneNumber.Create(command.Phone);
        if (phone.IsFailure)
        {
            return OtpErrors.Invalid;
        }

        var now = clock.GetUtcNow();
        var challenge = await challenges.GetLatestActiveAsync(phone.Value, now, cancellationToken);
        if (challenge is null)
        {
            return OtpErrors.Invalid;
        }

        // Reserved and committed on its own connection before the comparison: this command rolls back
        // on a wrong code, and the attempt must still count.
        if (!await attempts.TryReserveAttemptAsync(challenge.Id, now, cancellationToken))
        {
            return OtpErrors.TooManyAttempts;
        }

        if (!hasher.Verify(OtpDigits.Normalize(command.Code), challenge.CodeHash))
        {
            return OtpErrors.Invalid;
        }

        var consumed = challenge.Consume(now);
        return consumed.IsFailure ? consumed.Error : new OtpVerified(phone.Value.Value);
    }
}

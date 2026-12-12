using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Application.VerifyOtp;

/// <summary>
/// Proves that the caller owns a phone. Shared by the verify and sign-in commands, so signing in is one
/// command with one transaction instead of a command that sends another command.
/// </summary>
public sealed class OtpVerifier(IOtpChallengeRepository challenges, IOtpAttemptGate attempts, IOtpHasher hasher, TimeProvider clock)
{
    public async Task<Result<PhoneNumber>> VerifyAsync(string rawPhone, string code, CancellationToken ct)
    {
        // A bad phone, no active challenge and a wrong code all answer the same, so nothing is revealed.
        var phone = PhoneNumber.Create(rawPhone);
        if (phone.IsFailure)
        {
            return OtpErrors.Invalid;
        }

        var now = clock.GetUtcNow();
        // Sign-in only sees sign-in codes: a newer step-up code (Sheba change) neither signs anyone in
        // nor blocks a still-valid sign-in code.
        var challenge = await challenges.GetLatestActiveAsync(phone.Value, now, ct, OtpPurpose.SignIn);
        if (challenge is null || challenge.Purpose != OtpPurpose.SignIn)
        {
            return OtpErrors.Invalid;
        }

        // Reserved and committed on its own connection before the comparison: the command rolls back
        // on a wrong code, and the attempt must still count.
        if (!await attempts.TryReserveAttemptAsync(challenge.Id, now, ct))
        {
            return OtpErrors.TooManyAttempts;
        }

        if (!hasher.Verify(OtpDigits.Normalize(code), challenge.CodeHash))
        {
            return OtpErrors.Invalid;
        }

        var consumed = challenge.Consume(now);
        return consumed.IsFailure ? consumed.Error : phone.Value;
    }
}

using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Application.Abstractions;

/// <summary>Sends SMS. A fake in Development and tests; the real provider is an owner decision.</summary>
public interface ISmsSender
{
    Task SendOtpAsync(PhoneNumber phone, string code, CancellationToken ct);
}

/// <summary>
/// Encrypts an OTP code for the outbox payload (Data Protection, purpose-bound, expires with the OTP).
/// <see cref="Unprotect"/> returns null for a tampered or expired value; it never throws for bad input.
/// </summary>
public interface IOtpCodeProtector
{
    string Protect(string code);
    string? Unprotect(string protectedCode);
}

/// <summary>Random digits in production; a fixed code is allowed only in Development and Staging.</summary>
public interface IOtpCodeGenerator
{
    string Next();
    string NextAdminCode();
}

public interface IOtpChallengeRepository
{
    void Add(OtpChallenge challenge);

    /// <summary>
    /// The newest challenge of this phone and purpose that is neither consumed nor expired. The purpose
    /// defaults to sign-in; a newer step-up challenge must never shadow or sign in the sign-in flow.
    /// </summary>
    Task<OtpChallenge?> GetLatestActiveAsync(
        PhoneNumber phone, DateTimeOffset now, CancellationToken ct, OtpPurpose purpose = OtpPurpose.SignIn);

    /// <summary>The newest sign-in challenge of this phone, for the sign-in resend cooldown.</summary>
    Task<OtpChallenge?> GetLatestAsync(PhoneNumber phone, CancellationToken ct);

    /// <summary>The newest challenge of this phone and purpose, for a purpose-scoped resend cooldown.</summary>
    Task<OtpChallenge?> GetLatestAsync(PhoneNumber phone, OtpPurpose purpose, CancellationToken ct);

    /// <summary>The newest challenge of this phone and purpose, in any state, tracked so it can be consumed.</summary>
    Task<OtpChallenge?> GetLatestForPurposeAsync(PhoneNumber phone, OtpPurpose purpose, CancellationToken ct);

    /// <summary>
    /// Serializes issuing for one phone until the surrounding transaction ends, so parallel requests
    /// cannot all pass the cooldown and throttle checks before any of them is stored.
    /// </summary>
    Task LockPhoneForIssueAsync(PhoneNumber phone, CancellationToken ct);

    Task<int> CountIssuedSinceAsync(PhoneNumber phone, DateTimeOffset since, CancellationToken ct);
    Task<int> CountIssuedFromIpSinceAsync(string clientIp, DateTimeOffset since, CancellationToken ct);
    Task<int> CountIssuedFromDeviceSinceAsync(string deviceId, DateTimeOffset since, CancellationToken ct);
}

/// <summary>
/// Reserves one verification attempt atomically and commits it at once, outside the command's unit of
/// work: the command rolls back when the code is wrong, and the attempt must still count.
/// </summary>
public interface IOtpAttemptGate
{
    /// <returns>false when the challenge is consumed, expired or out of attempts.</returns>
    Task<bool> TryReserveAttemptAsync(Guid challengeId, DateTimeOffset now, CancellationToken ct);
}

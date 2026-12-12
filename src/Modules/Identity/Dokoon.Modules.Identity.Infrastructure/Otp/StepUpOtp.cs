using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.VerifyOtp;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Domain.Users;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Identity.Infrastructure.Otp;

/// <summary>
/// Step-up OTP for an already signed-in user: a fresh code to the user's own phone, the same
/// throttling as sign-in (the hourly phone/IP/device budgets are shared across purposes), a
/// purpose-scoped resend cooldown and a single-use, constant-time confirmation. It owns its
/// transaction because it is called from other modules' command handlers.
/// </summary>
internal sealed class StepUpOtp(
    IdentityDbContext db,
    IUserRepository users,
    IOtpChallengeRepository challenges,
    IOtpAttemptGate attempts,
    IOtpCodeGenerator generator,
    IOtpHasher hasher,
    IOtpCodeProtector protector,
    TimeProvider clock) : IStepUpOtp
{
    public async Task<Result<StepUpChallenge>> RequestAsync(
        Guid userId, OtpPurpose purpose, string? clientIp, string? deviceId, CancellationToken ct)
    {
        // Step-up is never the sign-in code: the login path issues SignIn challenges itself.
        if (purpose == OtpPurpose.SignIn)
        {
            return OtpErrors.Invalid;
        }

        var user = await users.GetByIdAsync(userId, ct);
        if (user is null || user.Status == UserStatus.Deleted)
        {
            return OtpErrors.Invalid;
        }

        var answer = new StepUpChallenge((int)OtpPolicy.ResendAfter.TotalSeconds, OtpPolicy.CodeLength);
        if (user.Status == UserStatus.Suspended)
        {
            // Same answer as usual, but no code: a suspended account cannot step up.
            return answer;
        }

        var phone = PhoneNumber.Create(user.Phone);
        if (phone.IsFailure)
        {
            return OtpErrors.Invalid;
        }

        var now = clock.GetUtcNow();
        var since = now - OtpPolicy.ThrottleWindow;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await challenges.LockPhoneForIssueAsync(phone.Value, ct);

        var latest = await challenges.GetLatestAsync(phone.Value, purpose, ct);
        if (latest is not null && !latest.CanResend(now))
        {
            return OtpErrors.ResendTooSoon;
        }

        if (await IsThrottledAsync(phone.Value, clientIp, deviceId, since, ct))
        {
            return OtpErrors.Throttled;
        }

        var code = generator.Next();
        var challenge = OtpChallenge.Issue(phone.Value, hasher.Hash(code), clientIp, deviceId, now, purpose);
        challenge.RequestSms(protector.Protect(code), now);
        challenges.Add(challenge);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return answer;
    }

    public async Task<Result> ConfirmAsync(Guid userId, OtpPurpose purpose, string code, CancellationToken ct)
    {
        var user = await users.GetByIdAsync(userId, ct);
        if (user is null || user.Status != UserStatus.Active)
        {
            return OtpErrors.Invalid;
        }

        var phone = PhoneNumber.Create(user.Phone);
        if (phone.IsFailure)
        {
            return OtpErrors.Invalid;
        }

        var now = clock.GetUtcNow();
        var challenge = await challenges.GetLatestForPurposeAsync(phone.Value, purpose, ct);
        if (challenge is null)
        {
            return OtpErrors.Invalid;
        }

        // Expired, consumed or out of attempts is decided before a comparison reserves another attempt.
        var canTry = challenge.EnsureCanBeTried(now);
        if (canTry.IsFailure)
        {
            return canTry.Error;
        }

        if (!await attempts.TryReserveAttemptAsync(challenge.Id, now, ct))
        {
            return OtpErrors.TooManyAttempts;
        }

        if (!hasher.Verify(OtpDigits.Normalize(code), challenge.CodeHash))
        {
            return OtpErrors.Invalid;
        }

        var consumed = challenge.Consume(now);
        if (consumed.IsFailure)
        {
            return consumed.Error;
        }

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    private async Task<bool> IsThrottledAsync(
        PhoneNumber phone, string? clientIp, string? deviceId, DateTimeOffset since, CancellationToken ct)
    {
        if (await challenges.CountIssuedSinceAsync(phone, since, ct) >= OtpPolicy.MaxPerPhone)
        {
            return true;
        }

        if (clientIp is not null && await challenges.CountIssuedFromIpSinceAsync(clientIp, since, ct) >= OtpPolicy.MaxPerIp)
        {
            return true;
        }

        return deviceId is not null
               && await challenges.CountIssuedFromDeviceSinceAsync(deviceId, since, ct) >= OtpPolicy.MaxPerDevice;
    }
}

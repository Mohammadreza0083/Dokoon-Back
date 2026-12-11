using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Domain.Users;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Identity.Application.RequestOtp;

/// <remarks>
/// E3 T1: a suspended user gets exactly the answer an unknown number gets (no enumeration), but no
/// challenge is stored and no SMS is sent. A deleted user's number counts as unknown (it signs up anew).
/// </remarks>
public sealed class RequestOtpCommandHandler(
    IOtpChallengeRepository challenges,
    IOtpCodeGenerator generator,
    IOtpHasher hasher,
    IOtpCodeProtector protector,
    IUserRepository users,
    TimeProvider clock) : ICommandHandler<RequestOtpCommand, Result<OtpRequested>>
{
    public async ValueTask<Result<OtpRequested>> Handle(RequestOtpCommand command, CancellationToken cancellationToken)
    {
        var phone = PhoneNumber.Create(command.Phone);
        if (phone.IsFailure)
        {
            return phone.Error;
        }

        var now = clock.GetUtcNow();
        var since = now - OtpPolicy.ThrottleWindow;

        await challenges.LockPhoneForIssueAsync(phone.Value, cancellationToken);

        if (await users.GetByPhoneAsync(phone.Value, cancellationToken) is { Status: UserStatus.Suspended })
        {
            return new OtpRequested((int)OtpPolicy.ResendAfter.TotalSeconds, OtpPolicy.CodeLength);
        }

        var latest = await challenges.GetLatestAsync(phone.Value, cancellationToken);
        if (latest is not null && !latest.CanResend(now))
        {
            return OtpErrors.ResendTooSoon;
        }

        if (await IsThrottledAsync(command, phone.Value, since, cancellationToken))
        {
            return OtpErrors.Throttled;
        }

        var code = generator.Next();
        var challenge = OtpChallenge.Issue(phone.Value, hasher.Hash(code), command.ClientIp, command.DeviceId, now);
        challenge.RequestSms(protector.Protect(code), now);
        challenges.Add(challenge);

        return new OtpRequested((int)OtpPolicy.ResendAfter.TotalSeconds, OtpPolicy.CodeLength);
    }

    private async Task<bool> IsThrottledAsync(RequestOtpCommand command, PhoneNumber phone, DateTimeOffset since, CancellationToken ct)
    {
        if (await challenges.CountIssuedSinceAsync(phone, since, ct) >= OtpPolicy.MaxPerPhone)
        {
            return true;
        }

        if (command.ClientIp is not null
            && await challenges.CountIssuedFromIpSinceAsync(command.ClientIp, since, ct) >= OtpPolicy.MaxPerIp)
        {
            return true;
        }

        return command.DeviceId is not null
               && await challenges.CountIssuedFromDeviceSinceAsync(command.DeviceId, since, ct) >= OtpPolicy.MaxPerDevice;
    }
}

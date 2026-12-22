using System.Security.Cryptography;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.Modules.Identity.Application.VerifyOtp;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Identity.Application.Admins;

public sealed record BeginAdminWebLoginCommand(string Identifier, string Password, string? ClientIp) : ICommand<Result<AdminWebChallenge>>
{
    public override string ToString() => nameof(BeginAdminWebLoginCommand);
}
public sealed record VerifyAdminWebLoginCommand(string ChallengeId, string Code) : ICommand<Result<AdminWebSignedIn>>
{
    public override string ToString() => nameof(VerifyAdminWebLoginCommand);
}

public sealed record ResendAdminWebLoginCommand(string ChallengeId, string? ClientIp) : ICommand<Result<AdminWebChallenge>>
{
    public override string ToString() => nameof(ResendAdminWebLoginCommand);
}

public sealed record AdminWebChallenge(Guid ChallengeId, int ResendAfterSec, int CodeLength, string PhoneMasked);
public sealed record AdminWebCity(Guid Id, string Name, bool Active);
public sealed record AdminWebProfile(Guid Id, string Name, string Email, string Role, AdminWebCity? City);
public sealed record AdminWebSignedIn(SessionTokens Tokens, AdminWebProfile Profile);

public interface IAdminWebProfiles
{
    Task<AdminUser?> FindByEmailAsync(string email, CancellationToken ct);
    Task<AdminWebProfile?> GetAsync(AdminUser admin, CancellationToken ct);
}

public sealed record GetAdminWebProfileQuery(Guid ActorUserId) : IQuery<Result<AdminWebProfile>>, IAdminRequest
{
    public string? Permission => null;
}

public sealed class GetAdminWebProfileValidator : AbstractValidator<GetAdminWebProfileQuery>
{
    public GetAdminWebProfileValidator() => RuleFor(x => x.ActorUserId).NotEmpty();
}

public sealed class GetAdminWebProfileHandler(IUserRepository users, IAdminUserRepository admins, IAdminWebProfiles profiles)
    : IQueryHandler<GetAdminWebProfileQuery, Result<AdminWebProfile>>
{
    public async ValueTask<Result<AdminWebProfile>> Handle(GetAdminWebProfileQuery query, CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(query.ActorUserId, cancellationToken);
        if (user is not { IsActive: true } || PhoneNumber.Create(user.Phone) is not { IsSuccess: true } phone ||
            await admins.GetByPhoneAsync(phone.Value, cancellationToken) is not { IsActive: true } admin ||
            await profiles.GetAsync(admin, cancellationToken) is not { } profile)
        {
            return CommonErrors.Forbidden;
        }

        return profile;
    }
}

public sealed class BeginAdminWebLoginValidator : AbstractValidator<BeginAdminWebLoginCommand>
{
    public BeginAdminWebLoginValidator()
    {
        RuleFor(x => x.Identifier).NotEmpty().MaximumLength(254);
        RuleFor(x => x.Password).Length(8, AdminPasswordPolicy.MaxLength);
        RuleFor(x => x.ClientIp).MaximumLength(64);
    }
}

public sealed class VerifyAdminWebLoginValidator : AbstractValidator<VerifyAdminWebLoginCommand>
{
    public VerifyAdminWebLoginValidator()
    {
        RuleFor(x => x.ChallengeId).NotEmpty().MaximumLength(128);
        RuleFor(x => x.Code).NotEmpty().MaximumLength(16);
    }
}

public sealed class ResendAdminWebLoginValidator : AbstractValidator<ResendAdminWebLoginCommand>
{
    public ResendAdminWebLoginValidator()
    {
        RuleFor(x => x.ChallengeId).NotEmpty().MaximumLength(128);
        RuleFor(x => x.ClientIp).MaximumLength(64);
    }
}

/// <summary>Uses the same password verifier for known and unknown identifiers.</summary>
public sealed class AdminPasswordCheck(IPasswordHasher hasher)
{
    private readonly string _dummyHash = hasher.Hash(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));

    public bool Matches(string password, string? storedHash)
        => hasher.Verify(password, storedHash ?? _dummyHash) && storedHash is not null;
}

public interface IAdminWebChallengeLookup
{
    Task<string?> PhoneOfAsync(Guid challengeId, CancellationToken ct);
}

public sealed class BeginAdminWebLoginHandler(IAdminUserRepository admins, AdminPasswordCheck passwords, IAdminLockout lockout,
    IOtpChallengeRepository challenges, IOtpCodeGenerator codes, IOtpHasher otpHasher, IOtpCodeProtector protector,
    TimeProvider clock, IAdminWebProfiles profiles) : ICommandHandler<BeginAdminWebLoginCommand, Result<AdminWebChallenge>>
{
    public async ValueTask<Result<AdminWebChallenge>> Handle(BeginAdminWebLoginCommand command, CancellationToken cancellationToken)
    {
        var identifier = command.Identifier.Trim();
        var phone = PhoneNumber.Create(identifier);
        var admin = phone.IsSuccess ? await admins.GetByPhoneAsync(phone.Value, cancellationToken)
            : await profiles.FindByEmailAsync(identifier, cancellationToken);
        var matches = passwords.Matches(command.Password, admin is { IsActive: true } ? admin.PasswordHash : null);
        var now = clock.GetUtcNow();
        if (admin is not { IsActive: true, NeedsPassword: false })
        {
            return AdminWebLoginErrors.Credentials;
        }

        if (!matches)
        {
            await lockout.RecordFailureAsync(admin.Id, now, cancellationToken);
            return AdminWebLoginErrors.Credentials;
        }

        if (await profiles.GetAsync(admin, cancellationToken) is null || PhoneNumber.Create(admin.Phone) is not { IsSuccess: true } mobile)
        {
            return AdminWebLoginErrors.Credentials;
        }

        if (await lockout.GetLockedUntilAsync(admin.Id, now, cancellationToken) is { } lockedUntil)
        {
            return AdminWebLoginErrors.Locked(lockedUntil, now);
        }

        await challenges.LockPhoneForIssueAsync(mobile.Value, cancellationToken);
        return await AdminWebCodes.IssueAsync(challenges, codes, otpHasher, protector, mobile.Value, command.ClientIp, now, cancellationToken);
    }
}

public sealed class FinishAdminWebLoginHandler(IAdminWebChallengeLookup lookup, IOtpChallengeRepository challenges,
    IAdminUserRepository admins, IAdminLockout lockout, IOtpAttemptGate attempts, IOtpCodeGenerator codes,
    IOtpHasher hasher, IOtpCodeProtector protector, SessionIssuer sessions, IAuditLog audit, TimeProvider clock, IAdminWebProfiles profiles)
    : ICommandHandler<VerifyAdminWebLoginCommand, Result<AdminWebSignedIn>>,
        ICommandHandler<ResendAdminWebLoginCommand, Result<AdminWebChallenge>>
{
    public async ValueTask<Result<AdminWebSignedIn>> Handle(VerifyAdminWebLoginCommand command, CancellationToken cancellationToken)
    {
        var selected = await FindAsync(command.ChallengeId, cancellationToken);
        if (selected is null)
        {
            return AdminWebLoginErrors.Otp;
        }

        var (phone, challenge, admin, profile, now) = selected.Value;
        if (await lockout.GetLockedUntilAsync(admin.Id, now, cancellationToken) is { } lockedUntil)
        {
            return AdminWebLoginErrors.Locked(lockedUntil, now);
        }

        if (!await attempts.TryReserveAttemptAsync(challenge.Id, now, cancellationToken))
        {
            return AdminWebLoginErrors.Otp;
        }

        if (!hasher.Verify(OtpDigits.Normalize(command.Code), challenge.CodeHash))
        {
            await lockout.RecordFailureAsync(admin.Id, now, cancellationToken);
            return await lockout.GetLockedUntilAsync(admin.Id, now, cancellationToken) is { } nextLock
                ? AdminWebLoginErrors.Locked(nextLock, now)
                : AdminWebLoginErrors.Otp;
        }

        if (challenge.Consume(now).IsFailure)
        {
            return AdminWebLoginErrors.Otp;
        }

        var result = await sessions.IssueAsync(phone, Audience.Admin, SessionPolicy.AdminBrowserDeviceId, cancellationToken);
        if (result.IsFailure)
        {
            return AdminWebLoginErrors.Otp;
        }

        await lockout.ResetAsync(admin.Id, cancellationToken);
        audit.Record(AuditEntry.Record(admin.Id, AuditActions.AdminSignedIn, "admin", admin.Id.ToString(), null, now));
        return new AdminWebSignedIn(result.Value, profile);
    }

    public async ValueTask<Result<AdminWebChallenge>> Handle(ResendAdminWebLoginCommand command, CancellationToken cancellationToken)
    {
        var selected = await FindAsync(command.ChallengeId, cancellationToken);
        if (selected is null)
        {
            return AdminWebLoginErrors.Otp;
        }

        var (phone, challenge, admin, _, now) = selected.Value;
        if (await lockout.GetLockedUntilAsync(admin.Id, now, cancellationToken) is { } lockedUntil)
        {
            return AdminWebLoginErrors.Locked(lockedUntil, now);
        }

        if (challenge.EnsureCanBeTried(now).IsFailure)
        {
            return AdminWebLoginErrors.Otp;
        }

        return await AdminWebCodes.IssueAsync(challenges, codes, hasher, protector, phone, command.ClientIp, now, cancellationToken);
    }

    private async Task<(PhoneNumber Phone, OtpChallenge Challenge, AdminUser Admin, AdminWebProfile Profile, DateTimeOffset Now)?> FindAsync(
        string challengeId, CancellationToken ct)
    {
        if (!Guid.TryParse(challengeId, out var id) ||
            await lookup.PhoneOfAsync(id, ct) is not { } rawPhone || PhoneNumber.Create(rawPhone) is not { IsSuccess: true } phone)
        {
            return null;
        }

        await challenges.LockPhoneForIssueAsync(phone.Value, ct);
        var now = clock.GetUtcNow();
        var challenge = await challenges.GetLatestForPurposeAsync(phone.Value, OtpPurpose.AdminWebLogin, ct);
        if (challenge is null || challenge.Id != id || challenge.ConsumedAt is not null || challenge.ExpiresAt <= now ||
            await admins.GetByPhoneAsync(phone.Value, ct) is not { IsActive: true, NeedsPassword: false } admin ||
            admin.PasswordChangedAt > challenge.CreatedAt ||
            await profiles.GetAsync(admin, ct) is not { } profile)
        {
            return null;
        }

        return (phone.Value, challenge, admin, profile, now);
    }
}

internal static class AdminWebCodes
{
    public static async Task<Result<AdminWebChallenge>> IssueAsync(IOtpChallengeRepository challenges, IOtpCodeGenerator codes,
        IOtpHasher hasher, IOtpCodeProtector protector, PhoneNumber phone, string? ip, DateTimeOffset now, CancellationToken ct)
    {
        var latest = await challenges.GetLatestForPurposeAsync(phone, OtpPurpose.AdminWebLogin, ct);
        var since = now - OtpPolicy.ThrottleWindow;
        if ((latest is not null && latest.ConsumedAt is null && !latest.CanResend(now)) ||
            await challenges.CountIssuedSinceAsync(phone, since, ct) >= OtpPolicy.MaxPerPhone ||
            (ip is not null && await challenges.CountIssuedFromIpSinceAsync(ip, since, ct) >= OtpPolicy.MaxPerIp))
        {
            return CommonErrors.RateLimited;
        }

        var code = codes.NextAdminCode();
        var challenge = OtpChallenge.Issue(phone, hasher.Hash(code), ip, null, now, OtpPurpose.AdminWebLogin);
        challenge.RequestSms(protector.Protect(code), now);
        challenges.Add(challenge);
        return new AdminWebChallenge(challenge.Id, (int)OtpPolicy.ResendAfter.TotalSeconds, OtpPolicy.AdminWebCodeLength,
            phone.Value[..4] + "***" + phone.Value[^4..]);
    }
}

internal static class AdminWebLoginErrors
{
    public static readonly Error Credentials = new("INVALID_CREDENTIALS", "Sign in to continue.", ErrorKind.Unauthorized);
    public static readonly Error Otp = new("OTP_INVALID", "Enter a valid sign-in code.", ErrorKind.Unauthorized);

    public static Error Locked(DateTimeOffset until, DateTimeOffset now)
        => new("LOCKED", "Try again later.", ErrorKind.RateLimited)
        {
            RetryAfterSec = (int)Math.Ceiling((until - now).TotalSeconds),
        };
}

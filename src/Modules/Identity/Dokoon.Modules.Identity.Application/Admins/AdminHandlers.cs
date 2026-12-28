using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.RequestOtp;
using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.Modules.Identity.Application.VerifyOtp;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Identity.Application.Admins;

internal static class AdminSignInCodes
{
    /// <summary>Stores a sign-in challenge and queues its SMS in the same transaction (outbox).</summary>
    public static void Issue(IOtpChallengeRepository challenges, IOtpCodeGenerator generator, IOtpHasher hasher,
        IOtpCodeProtector protector, PhoneNumber phone, string? clientIp, string? deviceId, DateTimeOffset now)
    {
        var code = generator.Next();
        var challenge = OtpChallenge.Issue(phone, hasher.Hash(code), clientIp, deviceId, now);
        challenge.RequestSms(protector.Protect(code), now);
        challenges.Add(challenge);
    }
}

/// <remarks>Same challenge store, code generator and outbox SMS path as the customer flow (E3 T5); only admins get a code.</remarks>
public sealed class RequestAdminOtpCommandHandler(
    IAdminUserRepository admins, IOtpChallengeRepository challenges, IOtpCodeGenerator generator, IOtpHasher hasher, IOtpCodeProtector protector, TimeProvider clock)
    : ICommandHandler<RequestAdminOtpCommand, Result<OtpRequested>>
{
    public async ValueTask<Result<OtpRequested>> Handle(RequestAdminOtpCommand command, CancellationToken cancellationToken)
    {
        var answer = new OtpRequested((int)OtpPolicy.ResendAfter.TotalSeconds, OtpPolicy.CodeLength);
        var phone = PhoneNumber.Create(command.Phone);
        if (phone.IsFailure || await admins.GetByPhoneAsync(phone.Value, cancellationToken) is not { IsActive: true })
        {
            return answer;
        }

        await challenges.LockPhoneForIssueAsync(phone.Value, cancellationToken);
        var now = clock.GetUtcNow();
        var since = now - OtpPolicy.ThrottleWindow;
        var latest = await challenges.GetLatestAsync(phone.Value, cancellationToken);
        if ((latest is not null && !latest.CanResend(now)) ||
            await challenges.CountIssuedSinceAsync(phone.Value, since, cancellationToken) >= OtpPolicy.MaxPerPhone ||
            (command.ClientIp is not null && await challenges.CountIssuedFromIpSinceAsync(command.ClientIp, since, cancellationToken) >= OtpPolicy.MaxPerIp) ||
            (command.DeviceId is not null && await challenges.CountIssuedFromDeviceSinceAsync(command.DeviceId, since, cancellationToken) >= OtpPolicy.MaxPerDevice))
        {
            return answer;
        }

        AdminSignInCodes.Issue(challenges, generator, hasher, protector, phone.Value, command.ClientIp, command.DeviceId, now);
        return answer;
    }
}

public sealed class AdminSignInCommandHandler(
    OtpVerifier verifier,
    IAdminUserRepository admins,
    IPasswordHasher passwords,
    IAdminLockout lockout,
    IAdminSetupTokens setupTokens,
    SessionIssuer sessions,
    IAuditLog audit,
    TimeProvider clock) : ICommandHandler<AdminSignInCommand, Result<AdminSignInResult>>
{
    public async ValueTask<Result<AdminSignInResult>> Handle(AdminSignInCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var verified = await verifier.VerifyAsync(command.Phone, command.Code, cancellationToken);
        if (verified.IsFailure ||
            await admins.GetByPhoneAsync(verified.Value, cancellationToken) is not { IsActive: true } admin ||
            await lockout.IsLockedAsync(admin.Id, now, cancellationToken))
        {
            return AdminErrors.SignInFailed;
        }

        if (admin.PasswordHash is not { } hash)
        {
            var setup = await setupTokens.IssueAsync(admin.Id, now, cancellationToken);
            return new AdminSignInResult(null, setup, []);
        }

        if (command.Password is null || !passwords.Verify(command.Password, hash))
        {
            await lockout.RecordFailureAsync(admin.Id, now, cancellationToken);
            return AdminErrors.SignInFailed;
        }

        var session = await sessions.IssueAsync(verified.Value, Audience.Admin, command.DeviceId, cancellationToken);
        if (session.IsFailure)
        {
            return AdminErrors.SignInFailed;
        }

        await lockout.ResetAsync(admin.Id, cancellationToken);
        audit.Record(AuditEntry.Record(admin.Id, AuditActions.AdminSignedIn, "admin", admin.Id.ToString(), null, now));
        return new AdminSignInResult(session.Value, null, admin.Permissions);
    }
}

public sealed class SetAdminPasswordCommandHandler(
    IAdminSetupTokens setupTokens, IAdminUserRepository admins, IPasswordHasher passwords, SessionIssuer sessions, IAuditLog audit,
    TimeProvider clock, IAdminWebProfiles profiles, IAdminLockout lockout)
    : ICommandHandler<SetAdminPasswordCommand, Result<AdminSignInResult>>
{
    public async ValueTask<Result<AdminSignInResult>> Handle(SetAdminPasswordCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var adminId = await setupTokens.RedeemAsync(command.SetupToken, now, cancellationToken);
        if (adminId is not { } id || await admins.GetByIdAsync(id, cancellationToken) is not { IsActive: true, NeedsPassword: true } admin)
        {
            return AdminErrors.SetupTokenInvalid;
        }

        var browser = SessionPolicy.IsAdminBrowser(Audience.Admin, command.DeviceId);
        var browserProfile = browser ? await profiles.GetAsync(admin, cancellationToken) : null;
        if (browser && (browserProfile is null || await lockout.IsLockedAsync(admin.Id, now, cancellationToken)))
        {
            return AdminErrors.SetupTokenInvalid;
        }

        var phone = PhoneNumber.Create(admin.Phone);
        if (phone.IsFailure)
        {
            return AdminErrors.SetupTokenInvalid;
        }

        var issued = await sessions.IssueAsync(phone.Value, Audience.Admin, command.DeviceId, cancellationToken);
        if (issued.IsFailure)
        {
            return AdminErrors.SetupTokenInvalid;
        }

        admin.SetPasswordHash(passwords.Hash(command.NewPassword), now);
        audit.Record(AuditEntry.Record(admin.Id, AuditActions.AdminPasswordSet, "admin", admin.Id.ToString(), null, now));
        if (browser)
        {
            await lockout.ResetAsync(admin.Id, cancellationToken);
            audit.Record(AuditEntry.Record(admin.Id, AuditActions.AdminSignedIn, "admin", admin.Id.ToString(), null, now));
        }

        return new AdminSignInResult(issued.Value, null, admin.Permissions, browserProfile);
    }
}

public sealed class ChangeAdminPasswordCommandHandler(
    OtpVerifier verifier, IAdminUserRepository admins, IUserRepository users, IPasswordHasher passwords, IAdminLockout lockout,
    ISessionRevoker revoker, IAuditLog audit, TimeProvider clock)
    : ICommandHandler<ChangeAdminPasswordCommand, Result>
{
    public async ValueTask<Result> Handle(ChangeAdminPasswordCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var user = await users.GetByIdAsync(command.ActorUserId, cancellationToken);
        if (user is not { IsActive: true })
        {
            return AdminErrors.SignInFailed;
        }

        var verified = await verifier.VerifyAsync(user.Phone, command.Code, cancellationToken);
        if (verified.IsFailure ||
            await admins.GetByPhoneAsync(verified.Value, cancellationToken) is not { IsActive: true, PasswordHash: { } hash } admin ||
            await lockout.IsLockedAsync(admin.Id, now, cancellationToken))
        {
            return AdminErrors.SignInFailed;
        }

        if (!passwords.Verify(command.CurrentPassword, hash))
        {
            await lockout.RecordFailureAsync(admin.Id, now, cancellationToken);
            return AdminErrors.SignInFailed;
        }

        admin.SetPasswordHash(passwords.Hash(command.NewPassword), now);
        await revoker.RevokeAllForUserExceptAsync(user.Id, command.SessionId, AdminPasswordPolicy.PasswordChangedReason, now, cancellationToken);
        await lockout.ResetAsync(admin.Id, cancellationToken);
        audit.Record(AuditEntry.Record(admin.Id, AuditActions.AdminPasswordChanged, "admin", admin.Id.ToString(), null, now));
        return Result.Success();
    }
}

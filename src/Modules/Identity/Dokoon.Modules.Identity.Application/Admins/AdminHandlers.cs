// TDD skeleton (E3): parameters are used by the implementation; remove this pragma with it.
#pragma warning disable CS9113
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.RequestOtp;
using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.Modules.Identity.Application.VerifyOtp;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Identity.Application.Admins;

/// <remarks>Same challenge store, code generator and SMS sender as the customer flow; only admins get a code.</remarks>
public sealed class RequestAdminOtpCommandHandler(
    IAdminUserRepository admins, IOtpChallengeRepository challenges, IOtpCodeGenerator generator, IOtpHasher hasher, ISmsSender sms, TimeProvider clock)
    : ICommandHandler<RequestAdminOtpCommand, Result<OtpRequested>>
{
    public ValueTask<Result<OtpRequested>> Handle(RequestAdminOtpCommand command, CancellationToken cancellationToken)
        => throw new NotImplementedException();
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
    public ValueTask<Result<AdminSignInResult>> Handle(AdminSignInCommand command, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

public sealed class SetAdminPasswordCommandHandler(
    IAdminSetupTokens setupTokens, IAdminUserRepository admins, IPasswordHasher passwords, SessionIssuer sessions, IAuditLog audit, TimeProvider clock)
    : ICommandHandler<SetAdminPasswordCommand, Result<AdminSignInResult>>
{
    public ValueTask<Result<AdminSignInResult>> Handle(SetAdminPasswordCommand command, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

public sealed class ChangeAdminPasswordCommandHandler(
    OtpVerifier verifier, IAdminUserRepository admins, IUserRepository users, IPasswordHasher passwords, IAdminLockout lockout,
    ISessionRevoker revoker, IAuditLog audit, TimeProvider clock)
    : ICommandHandler<ChangeAdminPasswordCommand, Result>
{
    public ValueTask<Result> Handle(ChangeAdminPasswordCommand command, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

public sealed class CreateAdminCommandHandler(IAdminUserRepository admins, IAuditLog audit, TimeProvider clock)
    : ICommandHandler<CreateAdminCommand, Result<Guid>>
{
    public ValueTask<Result<Guid>> Handle(CreateAdminCommand command, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

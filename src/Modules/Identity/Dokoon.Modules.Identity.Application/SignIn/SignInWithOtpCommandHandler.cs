using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.Modules.Identity.Application.VerifyOtp;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Identity.Application.SignIn;

#pragma warning disable CS9113 // red phase: removed with the implementation

public sealed class SignInWithOtpCommandHandler(OtpVerifier verifier, SessionIssuer issuer, IPartnerStatusReader partners)
    : ICommandHandler<SignInWithOtpCommand, Result<SignedIn>>
{
    public ValueTask<Result<SignedIn>> Handle(SignInWithOtpCommand command, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

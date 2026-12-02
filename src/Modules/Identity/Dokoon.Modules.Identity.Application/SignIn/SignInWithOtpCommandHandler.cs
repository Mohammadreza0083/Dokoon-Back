using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.Modules.Identity.Application.VerifyOtp;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Identity.Application.SignIn;

/// <summary>
/// Verify and issue in one command, so the consumed code, a new user and the session commit together
/// (or not at all). The attempt counter still commits on its own connection (see <see cref="OtpVerifier"/>).
/// </summary>
public sealed class SignInWithOtpCommandHandler(OtpVerifier verifier, SessionIssuer issuer, IPartnerStatusReader partners)
    : ICommandHandler<SignInWithOtpCommand, Result<SignedIn>>
{
    public async ValueTask<Result<SignedIn>> Handle(SignInWithOtpCommand command, CancellationToken cancellationToken)
    {
        var phone = await verifier.VerifyAsync(command.Phone, command.Code, cancellationToken);
        if (phone.IsFailure)
        {
            return phone.Error;
        }

        var tokens = await issuer.IssueAsync(phone.Value, command.App.ToAudience(), command.DeviceId, cancellationToken);
        if (tokens.IsFailure)
        {
            return tokens.Error;
        }

        var status = command.App switch
        {
            ClientApp.Restaurant => await partners.RestaurantStatusAsync(tokens.Value.UserId, cancellationToken),
            ClientApp.Courier => await partners.CourierStatusAsync(tokens.Value.UserId, cancellationToken),
            _ => null,
        };

        return new SignedIn(tokens.Value, phone.Value.Value, status);
    }
}

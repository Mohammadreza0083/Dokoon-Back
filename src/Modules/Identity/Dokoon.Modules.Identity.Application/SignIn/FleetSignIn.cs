using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.Modules.Identity.Application.VerifyOtp;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Identity.Application.SignIn;

/// <summary>Fleet manager sign-in: the code is checked first, the fleet membership second (no account enumeration).</summary>
public sealed record FleetSignInCommand(string Phone, string Code, string? DeviceId) : ICommand<Result<FleetSignedIn>>;

public sealed record FleetSignedIn(SessionTokens Tokens, FleetSummary Fleet);

public sealed class FleetSignInValidator : AbstractValidator<FleetSignInCommand>
{
    public FleetSignInValidator()
    {
        RuleFor(x => x.Phone).NotEmpty();
        RuleFor(x => x.Code).NotEmpty();
    }
}

public static class FleetSignInErrors
{
    public static readonly Error NotFleetManager = new("NOT_FLEET_MANAGER", "This account does not manage a fleet.", ErrorKind.Forbidden);
}

public sealed class FleetSignInHandler(
    OtpVerifier verifier, IUserRepository users, SessionIssuer issuer, IFleetManagerQuery fleets)
    : ICommandHandler<FleetSignInCommand, Result<FleetSignedIn>>
{
    public async ValueTask<Result<FleetSignedIn>> Handle(FleetSignInCommand command, CancellationToken cancellationToken)
    {
        // First the code: answering "not a manager" before checking it would reveal which numbers manage fleets.
        var phone = await verifier.VerifyAsync(command.Phone, command.Code, cancellationToken);
        if (phone.IsFailure)
        {
            return phone.Error;
        }

        var user = await users.GetByPhoneAsync(phone.Value, cancellationToken);
        if (user is null || !user.IsActive || !await fleets.IsManagerAsync(user.Id, cancellationToken))
        {
            return FleetSignInErrors.NotFleetManager;
        }

        var fleet = await fleets.FleetOfAsync(user.Id, cancellationToken);
        if (fleet is null)
        {
            return FleetSignInErrors.NotFleetManager;
        }

        var tokens = await issuer.IssueAsync(phone.Value, Audience.FleetManager, command.DeviceId, cancellationToken);
        return tokens.IsFailure ? tokens.Error : new FleetSignedIn(tokens.Value, fleet);
    }
}

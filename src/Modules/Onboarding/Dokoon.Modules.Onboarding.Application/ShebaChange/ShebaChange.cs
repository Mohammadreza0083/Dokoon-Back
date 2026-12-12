using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Onboarding.Application.Abstractions;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Onboarding.Application.ShebaChange;

public sealed record StepUpChallengeDto(int ResendAfterSec, int CodeLength);

public sealed record ShebaChangeInput(string? Sheba, string? OtpCode);

/// <summary>Which partner surface asked; the endpoints never see the domain enum.</summary>
public enum PartnerSurface { Restaurant, Courier }

public sealed record RequestShebaChangeOtpCommand(Guid UserId, PartnerSurface Surface, string? ClientIp, string? DeviceId)
    : ICommand<Result<StepUpChallengeDto>>;

public sealed record RequestShebaChangeCommand(Guid UserId, PartnerSurface Surface, ShebaChangeInput Input) : ICommand<Result>;

public sealed class RequestShebaChangeOtpValidator : AbstractValidator<RequestShebaChangeOtpCommand>
{
    public RequestShebaChangeOtpValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Surface).IsInEnum();
    }
}

public sealed class RequestShebaChangeValidator : AbstractValidator<RequestShebaChangeCommand>
{
    public RequestShebaChangeValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Surface).IsInEnum();
        RuleFor(x => x.Input.Sheba).NotEmpty();
        RuleFor(x => x.Input.OtpCode).NotEmpty();
    }
}

/// <summary>
/// B-31: a fresh, purpose-bound code goes to the account's own phone (never a number from the client),
/// and the change is stored only after it is confirmed. The Sheba is validated before the code is used,
/// so a typo never costs the user the code.
/// </summary>
public sealed partial class ShebaChangeHandler(
    IRestaurantApplications applications,
    ICouriers couriers,
    IShebaChangeRequests requests,
    IStepUpOtp stepUp,
    TimeProvider clock,
    ILogger<ShebaChangeHandler>? logger = null)
    : ICommandHandler<RequestShebaChangeOtpCommand, Result<StepUpChallengeDto>>,
      ICommandHandler<RequestShebaChangeCommand, Result>
{
    public async ValueTask<Result<StepUpChallengeDto>> Handle(RequestShebaChangeOtpCommand command, CancellationToken cancellationToken)
    {
        var kind = KindOf(command.Surface);
        var current = await CurrentShebaAsync(kind, command.UserId, cancellationToken);
        if (current.IsFailure)
        {
            return current.Error;
        }

        var challenge = await stepUp.RequestAsync(
            command.UserId, OtpPurpose.ShebaChange, command.ClientIp, command.DeviceId, cancellationToken);
        return challenge.IsFailure
            ? challenge.Error
            : new StepUpChallengeDto(challenge.Value.ResendAfterSec, challenge.Value.CodeLength);
    }

    public async ValueTask<Result> Handle(RequestShebaChangeCommand command, CancellationToken cancellationToken)
    {
        var kind = KindOf(command.Surface);
        var current = await CurrentShebaAsync(kind, command.UserId, cancellationToken);
        if (current.IsFailure)
        {
            return current.Error;
        }

        var next = Sheba.Create(command.Input.Sheba);
        if (next.IsFailure)
        {
            return next.Error.AtField("sheba");
        }

        if (await requests.HasPendingAsync(command.UserId, kind, cancellationToken))
        {
            return OnboardingErrors.ShebaChangePending;
        }

        var parsedCurrent = Sheba.Create(current.Value);
        if (parsedCurrent.IsSuccess && parsedCurrent.Value.Value == next.Value.Value)
        {
            return OnboardingErrors.ShebaUnchanged;
        }

        var confirmed = await stepUp.ConfirmAsync(
            command.UserId, OtpPurpose.ShebaChange, command.Input.OtpCode ?? string.Empty, cancellationToken);
        if (confirmed.IsFailure)
        {
            return confirmed.Error;
        }

        var request = ShebaChangeRequest.Request(
            command.UserId, kind, current.Value, next.Value.Value, hasPending: false, clock.GetUtcNow());
        if (request.IsFailure)
        {
            return request.Error;
        }

        requests.Add(request.Value);
        LogRequested(logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<ShebaChangeHandler>.Instance,
            command.UserId, command.Surface);
        return Result.Success();
    }

    private static DocumentOwner KindOf(PartnerSurface surface)
        => surface == PartnerSurface.Restaurant ? DocumentOwner.Restaurant : DocumentOwner.Courier;

    /// <summary>The current account of an eligible partner; the same error shapes for both kinds.</summary>
    private async Task<Result<string>> CurrentShebaAsync(DocumentOwner kind, Guid userId, CancellationToken ct)
    {
        if (kind == DocumentOwner.Restaurant)
        {
            var application = await applications.FindAsync(userId, ct);
            return application is { Status: RestaurantApplicationStatus.Active }
                ? application.Sheba
                : OnboardingErrors.NotRegistered;
        }

        var courier = await couriers.FindAsync(userId, ct);
        if (courier is null)
        {
            return OnboardingErrors.NotRegistered;
        }

        if (courier.FleetId is not null)
        {
            return OnboardingErrors.FleetDriverNoSheba;
        }

        return courier.Status == CourierStatus.Approved && courier.Sheba is { Length: > 0 } sheba
            ? sheba
            : OnboardingErrors.NotRegistered;
    }

    // Audit trail without the account number or any other sensitive value.
    [LoggerMessage(Level = LogLevel.Information, Message = "Sheba change requested for {UserId} ({Surface})")]
    private static partial void LogRequested(ILogger logger, Guid userId, PartnerSurface surface);
}

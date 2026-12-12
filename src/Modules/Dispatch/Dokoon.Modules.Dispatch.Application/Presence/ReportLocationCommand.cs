using Dokoon.Modules.Dispatch.Domain;
using Dokoon.Modules.Dispatch.Domain.Presence;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Presence;

public sealed record ReportLocationCommand(double Lat, double Lng, DateTimeOffset? At, Guid UserId = default) : ICommand<Result>;

public sealed class ReportLocationCommandValidator : AbstractValidator<ReportLocationCommand>
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan MaxAhead = TimeSpan.FromSeconds(30);

    public ReportLocationCommandValidator(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);

        RuleFor(command => command.Lat).InclusiveBetween(-90, 90);
        RuleFor(command => command.Lng).InclusiveBetween(-180, 180);
        RuleFor(command => command.At)
            .Must(at => at is null || IsWithinWindow(at.Value, clock.GetUtcNow()))
            .WithMessage("The reported time must be within the last 5 minutes and the next 30 seconds.");
    }

    private static bool IsWithinWindow(DateTimeOffset at, DateTimeOffset now) => at >= now - MaxAge && at <= now + MaxAhead;
}

public sealed class ReportLocationCommandHandler(ICourierPresenceStore presence, TimeProvider clock)
    : ICommandHandler<ReportLocationCommand, Result>
{
    public async ValueTask<Result> Handle(ReportLocationCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();

        // The validator already bounds the numbers; this keeps the domain invariant even if one is bypassed.
        var location = GeoPoint.Create(request.Lat, request.Lng);
        if (location.IsFailure)
        {
            return location.Error;
        }

        var courier = await presence.GetAsync(request.UserId, cancellationToken);
        if (courier is null)
        {
            return DispatchErrors.NotOnline;
        }

        var reported = courier.Report(location.Value, request.At ?? now, now);
        if (reported.IsFailure)
        {
            return reported;
        }

        await presence.SaveAsync(cancellationToken);
        return Result.Success();
    }
}

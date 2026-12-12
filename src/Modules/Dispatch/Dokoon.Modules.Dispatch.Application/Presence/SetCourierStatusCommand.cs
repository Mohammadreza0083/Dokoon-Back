using Dokoon.Modules.Dispatch.Domain;
using Dokoon.Modules.Dispatch.Domain.Presence;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Presence;

public sealed record SetCourierStatusCommand(bool Online, Guid UserId = default) : ICommand<Result<CourierStatusDto>>;

public sealed record CourierStatusDto(bool Online);

public sealed class SetCourierStatusCommandValidator : AbstractValidator<SetCourierStatusCommand> { }

public sealed class SetCourierStatusCommandHandler(ICourierPresenceStore presence, ICourierDirectory couriers, TimeProvider clock)
    : ICommandHandler<SetCourierStatusCommand, Result<CourierStatusDto>>
{
    public async ValueTask<Result<CourierStatusDto>> Handle(SetCourierStatusCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();

        // Every go-online asks the directory again: a suspension or a fleet deactivation applies at once.
        if (request.Online && !await couriers.CanWorkAsync(request.UserId, cancellationToken))
        {
            return DispatchErrors.CourierNotAllowed;
        }

        var courier = await presence.GetAsync(request.UserId, cancellationToken);
        if (courier is null)
        {
            var fleetId = (await couriers.CardAsync(request.UserId, cancellationToken))?.FleetId;
            courier = CourierPresence.Create(request.UserId, fleetId);
            presence.Add(courier);
        }

        var changed = request.Online ? courier.GoOnline(now) : courier.GoOffline(now);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        await presence.SaveAsync(cancellationToken);
        return new CourierStatusDto(courier.Online);
    }
}

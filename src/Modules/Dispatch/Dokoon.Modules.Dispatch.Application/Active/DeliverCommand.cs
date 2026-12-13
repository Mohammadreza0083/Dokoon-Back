using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Application.Presence;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Active;

public sealed record DeliverCommand(Guid OrderId, long? CashCollected) : ICommand<Result<DeliverResultDto>>;

public sealed record DeliverResultDto(long Earn, bool CashMismatch);

public sealed class DeliverCommandValidator : AbstractValidator<DeliverCommand>
{
    public DeliverCommandValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.CashCollected).GreaterThanOrEqualTo(0);
    }
}

public sealed class DeliverCommandHandler(IDeliveryJobStore jobs, ICourierPresenceStore presence, ICurrentUser currentUser,
    TimeProvider clock) : ICommandHandler<DeliverCommand, Result<DeliverResultDto>>
{
    public async ValueTask<Result<DeliverResultDto>> Handle(DeliverCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var courierId = currentUser.UserId;
        var job = await jobs.LockForCourierAsync(request.OrderId, courierId, cancellationToken, includeDelivered: true);
        if (job is null)
        {
            return CommonErrors.NotFound;
        }

        var row = job.Status == JobStatus.Assigned ? await presence.GetAsync(courierId, cancellationToken) : null;
        if (row?.ActiveJobId == job.Id)
        {
            // Jobs assigned before fleet snapshots were stored can still use their occupied presence.
            job.RestoreFleet(row.FleetId);
        }

        var result = job.Deliver(courierId, request.CashCollected, clock.GetUtcNow());
        if (result.IsFailure)
        {
            return result.Error;
        }

        if (row?.ActiveJobId == job.Id)
        {
            row.Free();
        }

        return new DeliverResultDto(result.Value.Earn, result.Value.CashMismatch);
    }
}

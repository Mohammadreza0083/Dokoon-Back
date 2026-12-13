using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Domain;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Active;

public sealed record AdvanceStageCommand(Guid OrderId, string Stage, IReadOnlyList<Guid>? CheckedItems) : ICommand<Result<ActiveOrderDto>>;

public sealed class AdvanceStageCommandValidator : AbstractValidator<AdvanceStageCommand>
{
    public AdvanceStageCommandValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.Stage).Must(stage => stage is "pickup" or "toCust" or "handover");
    }
}

public sealed class AdvanceStageCommandHandler(IDeliveryJobStore jobs, IOrderDispatchInfo orders, ICurrentUser currentUser,
    TimeProvider clock) : ICommandHandler<AdvanceStageCommand, Result<ActiveOrderDto>>
{
    public async ValueTask<Result<ActiveOrderDto>> Handle(AdvanceStageCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var job = await jobs.LockForCourierAsync(request.OrderId, currentUser.UserId, cancellationToken);
        if (job is null)
        {
            return CommonErrors.NotFound;
        }

        var order = await orders.GetAsync(job.OrderId, cancellationToken);
        if (order is null)
        {
            return CommonErrors.NotFound;
        }

        var stage = request.Stage switch
        {
            "pickup" => DeliveryStage.Pickup,
            "toCust" => DeliveryStage.ToCust,
            "handover" => DeliveryStage.Handover,
            _ => (DeliveryStage?)null,
        };
        if (stage is null)
        {
            return DispatchErrors.StageInvalid;
        }

        var result = job.Advance(stage.Value, request.CheckedItems ?? [], order.Lines.Select(line => line.LineId).ToArray(),
            order.Status, clock.GetUtcNow());
        return result.IsFailure ? result.Error : job.ToActiveOrder(order);
    }
}

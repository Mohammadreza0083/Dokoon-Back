using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Domain;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Active;

public sealed record ReportUnreachableCommand(Guid OrderId) : ICommand<Result>;

public sealed class ReportUnreachableCommandValidator : AbstractValidator<ReportUnreachableCommand>
{
    public ReportUnreachableCommandValidator() => RuleFor(command => command.OrderId).NotEmpty();
}

public sealed class ReportUnreachableCommandHandler(IDeliveryJobStore jobs, ICurrentUser currentUser, TimeProvider clock)
    : ICommandHandler<ReportUnreachableCommand, Result>
{
    private static readonly TimeSpan RepeatWindow = TimeSpan.FromMinutes(2);

    public async ValueTask<Result> Handle(ReportUnreachableCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var job = await jobs.LockForCourierAsync(request.OrderId, currentUser.UserId, cancellationToken);
        if (job is null)
        {
            return CommonErrors.NotFound;
        }

        if (job.Stage is not (DeliveryStage.ToCust or DeliveryStage.Handover))
        {
            return DispatchErrors.StageInvalid;
        }

        var now = clock.GetUtcNow();
        if (!await jobs.HasRecentUnreachableAsync(job.Id, now - RepeatWindow, cancellationToken))
        {
            jobs.Add(job.ReportIssue(DeliveryIssue.Unreachable, null, now));
        }

        return Result.Success();
    }
}

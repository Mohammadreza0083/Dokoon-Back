using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Active;

public sealed record ReportIssueCommand(Guid OrderId, string Reason) : ICommand<Result>;

public sealed class ReportIssueCommandValidator : AbstractValidator<ReportIssueCommand>
{
    public ReportIssueCommandValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.Reason).NotEmpty().Length(3, 300);
    }
}

public sealed class ReportIssueCommandHandler(IDeliveryJobStore jobs, ICurrentUser currentUser, TimeProvider clock)
    : ICommandHandler<ReportIssueCommand, Result>
{
    public async ValueTask<Result> Handle(ReportIssueCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var job = await jobs.LockForCourierAsync(request.OrderId, currentUser.UserId, cancellationToken);
        if (job is null)
        {
            return CommonErrors.NotFound;
        }

        jobs.Add(job.ReportIssue(DeliveryIssue.Issue, request.Reason, clock.GetUtcNow()));
        return Result.Success();
    }
}

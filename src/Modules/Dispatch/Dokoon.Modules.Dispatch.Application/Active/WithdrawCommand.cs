using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Application.Presence;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Active;

public sealed record WithdrawCommand(Guid OrderId, string Reason) : ICommand<Result>;

public sealed class WithdrawCommandValidator : AbstractValidator<WithdrawCommand>
{
    public WithdrawCommandValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.Reason).NotEmpty().Length(3, 300);
    }
}

public sealed class WithdrawCommandHandler(IDeliveryJobStore jobs, ICourierPresenceStore presence, ICurrentUser currentUser,
    TimeProvider clock) : ICommandHandler<WithdrawCommand, Result>
{
    public async ValueTask<Result> Handle(WithdrawCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var courierId = currentUser.UserId;
        var job = await jobs.LockForCourierAsync(request.OrderId, courierId, cancellationToken);
        if (job is null)
        {
            return CommonErrors.NotFound;
        }

        var result = job.Withdraw(courierId, request.Reason, clock.GetUtcNow());
        if (result.IsSuccess)
        {
            await presence.FreeJobAsync(courierId, job.Id, cancellationToken);
        }

        return result;
    }
}

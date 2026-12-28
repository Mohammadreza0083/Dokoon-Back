using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Offers;

public sealed record RejectOfferCommand(Guid OfferId) : ICommand<Result>;

public sealed class RejectOfferCommandValidator : AbstractValidator<RejectOfferCommand>
{
    public RejectOfferCommandValidator() => RuleFor(command => command.OfferId).NotEmpty();
}

/// <summary>Idempotent and silent: a foreign offer id is the only case that answers 404.</summary>
public sealed class RejectOfferCommandHandler(
    IDeliveryJobStore jobs, ICurrentUser currentUser, TimeProvider clock)
    : ICommandHandler<RejectOfferCommand, Result>
{
    public async ValueTask<Result> Handle(RejectOfferCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var offer = await jobs.GetOfferAsync(request.OfferId, cancellationToken);
        if (offer is null)
        {
            return Result.Success();
        }

        if (offer.CourierUserId != currentUser.UserId)
        {
            return CommonErrors.NotFound;
        }

        var job = await jobs.LockByOfferIdAsync(request.OfferId, cancellationToken);
        if (job is null)
        {
            return Result.Success();
        }

        var rejected = job.Reject(request.OfferId, currentUser.UserId, clock.GetUtcNow());
        if (rejected.IsFailure)
        {
            return rejected.Error;
        }

        await jobs.SaveAsync(cancellationToken);
        return Result.Success();
    }
}

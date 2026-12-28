using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Application.Active;
using Dokoon.Modules.Dispatch.Application.Presence;
using Dokoon.Modules.Dispatch.Domain;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Offers;

public sealed record AcceptOfferCommand(Guid OfferId) : ICommand<Result<ActiveOrderDto>>;

public sealed class AcceptOfferCommandValidator : AbstractValidator<AcceptOfferCommand>
{
    public AcceptOfferCommandValidator() => RuleFor(command => command.OfferId).NotEmpty();
}

/// <summary>
/// First accept wins. The job is claimed with one conditional update, so of several couriers
/// accepting at once exactly one is assigned; the rest hear OFFER_UNAVAILABLE.
/// </summary>
public sealed class AcceptOfferCommandHandler(
    IDeliveryJobStore jobs,
    ICourierPresenceStore presence,
    ICourierDirectory couriers,
    IUserDirectory users,
    ICourierNotifier notifier,
    IOrderDispatchInfo orders,
    ICurrentUser currentUser,
    TimeProvider clock, ICourierEarningPolicy earnings) : ICommandHandler<AcceptOfferCommand, Result<ActiveOrderDto>>
{
    public async ValueTask<Result<ActiveOrderDto>> Handle(AcceptOfferCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var courierUserId = currentUser.UserId;
        var job = await jobs.LockByOfferIdAsync(request.OfferId, cancellationToken);
        if (job is null)
        {
            return DispatchErrors.OfferUnavailable;
        }

        var now = clock.GetUtcNow();
        var accepted = job.Accept(request.OfferId, courierUserId, now);
        if (accepted.IsFailure)
        {
            return accepted.Error;
        }

        var outcome = await jobs.TryAssignAsync(job.Id, courierUserId, now, cancellationToken);
        if (outcome == AssignOutcome.Unavailable)
        {
            return DispatchErrors.OfferUnavailable;
        }

        if (outcome == AssignOutcome.Busy)
        {
            return DispatchErrors.AlreadyBusy;
        }

        if (!await couriers.CanWorkAsync(courierUserId, cancellationToken))
        {
            return DispatchErrors.CourierNotAllowed;
        }

        var row = await presence.GetAsync(courierUserId, cancellationToken);
        if (row is null || !row.Online)
        {
            return DispatchErrors.NotOnline;
        }

        row.Occupy(job.Id);
        var card = await couriers.CardAsync(courierUserId, cancellationToken);
        var phone = await users.PhoneOfAsync(courierUserId, cancellationToken) ?? string.Empty;
        job.SnapshotCommission(await earnings.RateForAsync(card, cancellationToken));
        job.AnnounceAssignment(Ids.New(), now, card?.FleetId, card?.Name ?? string.Empty, phone);
        var revoked = job.RevokePending(request.OfferId, now);
        await jobs.SaveAsync(cancellationToken);

        foreach (var offer in revoked)
        {
            await notifier.OfferRevokedAsync(offer.CourierUserId, offer.Id, "taken", cancellationToken);
        }

        var order = await orders.GetAsync(job.OrderId, cancellationToken);
        return order is null ? CommonErrors.NotFound : job.ToActiveOrder(order);
    }
}

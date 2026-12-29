using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Application.Presence;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Offers;

public sealed record ListOffersQuery : IQuery<Result<IReadOnlyList<OfferDto>>>;

public sealed record OfferDto(Guid Id, string Rest, string FromArea, string ToArea, double Km, double KmToRest,
    int Minutes, long Earn, bool Cash, DateTimeOffset ExpiresAt, int Wave = 1)
{
    /// <summary>Couriers are only offered platform deliveries, so the contract allows a single value here.</summary>
    public string FulfillmentType { get; } = "DELIVERY";

    /// <summary>See <see cref="FulfillmentType"/>: always the platform fleet.</summary>
    public string DeliveryProvider { get; } = "LOGHMECHI";
}

public sealed class ListOffersQueryHandler(
    IDeliveryJobStore jobs, ICourierPresenceStore presence, IOrderDispatchInfo orders, ICurrentUser currentUser,
    TimeProvider clock, ICourierEarningPolicy earnings) : IQueryHandler<ListOffersQuery, Result<IReadOnlyList<OfferDto>>>
{
    public async ValueTask<Result<IReadOnlyList<OfferDto>>> Handle(ListOffersQuery request, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var courier = await presence.GetAsync(currentUser.UserId, cancellationToken);
        var offers = await jobs.ListPendingForCourierAsync(currentUser.UserId, now, cancellationToken);
        var result = new List<OfferDto>(offers.Count);
        var rate = offers.Count == 0 ? 0m : await earnings.RateForAsync(currentUser.UserId, cancellationToken);
        foreach (var offer in offers)
        {
            if (offer.Job is not { } job)
            {
                continue;
            }

            var order = await orders.GetAsync(job.OrderId, cancellationToken);
            if (order is not null)
            {
                result.Add(offer.ToOffer(job, order, courier?.Location, rate));
            }
        }

        return result.OrderBy(offer => offer.ExpiresAt).ToArray();
    }
}

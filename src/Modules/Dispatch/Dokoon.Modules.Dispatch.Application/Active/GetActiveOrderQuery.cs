using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Active;

public sealed record GetActiveOrderQuery : IQuery<Result<ActiveOrderDto?>>
{
    public Guid? OrderId { get; init; }
    public Guid? OfferId { get; init; }
}

public sealed class GetActiveOrderQueryValidator : AbstractValidator<GetActiveOrderQuery>
{
    public GetActiveOrderQueryValidator()
    {
        RuleFor(query => query.OrderId).NotEqual(Guid.Empty);
        RuleFor(query => query.OfferId).NotEqual(Guid.Empty);
    }
}

public sealed class GetActiveOrderQueryHandler(IDeliveryJobStore jobs, IOrderDispatchInfo orders, ICurrentUser currentUser)
    : IQueryHandler<GetActiveOrderQuery, Result<ActiveOrderDto?>>
{
    public async ValueTask<Result<ActiveOrderDto?>> Handle(GetActiveOrderQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var courierId = currentUser.UserId;
        var job = await jobs.GetAssignedForCourierAsync(courierId, cancellationToken);
        if (job is null || (request.OrderId is { } orderId && job.OrderId != orderId)
            || (request.OfferId is { } offerId && !job.Offers.Any(offer =>
                offer.Id == offerId && offer.CourierUserId == courierId && offer.Status == OfferStatus.Accepted)))
        {
            return Result<ActiveOrderDto?>.Success(null);
        }

        var order = await orders.GetAsync(job.OrderId, cancellationToken);
        return Result<ActiveOrderDto?>.Success(order is null ? null : job.ToActiveOrder(order));
    }
}

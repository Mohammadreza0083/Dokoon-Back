using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Promotions.Application.Promos;

public sealed record PromoDto(string Code, string Title, string Sub, string Badge, DateTimeOffset ExpiresAt);

public sealed record ListPromosQuery(Guid UserId, Guid? CityId) : IQuery<Result<IReadOnlyList<PromoDto>>>;

public sealed class ListPromosQueryValidator : AbstractValidator<ListPromosQuery>
{
    public ListPromosQueryValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();
        RuleFor(query => query.CityId).Must(id => id != Guid.Empty);
    }
}

public sealed class ListPromosQueryHandler(IPromotionReads reads, ICustomerOrderHistory history)
    : IQueryHandler<ListPromosQuery, Result<IReadOnlyList<PromoDto>>>
{
    public async ValueTask<Result<IReadOnlyList<PromoDto>>> Handle(ListPromosQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var hasPriorOrder = await history.HasPriorOrderAsync(request.UserId, cancellationToken);
        return Result<IReadOnlyList<PromoDto>>.Success(
            await reads.PromosAsync(request.UserId, request.CityId, hasPriorOrder, cancellationToken));
    }
}

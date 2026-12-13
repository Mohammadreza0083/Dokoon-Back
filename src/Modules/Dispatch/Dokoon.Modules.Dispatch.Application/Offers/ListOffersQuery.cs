// TDD skeleton (E7)
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Offers;


public sealed record ListOffersQuery : IQuery<Result<IReadOnlyList<OfferDto>>>;

public sealed record OfferDto(Guid Id, string Rest, string FromArea, string ToArea, double Km, double KmToRest,
    int Minutes, long Earn, bool Cash, DateTimeOffset ExpiresAt);

public sealed class ListOffersQueryHandler : IQueryHandler<ListOffersQuery, Result<IReadOnlyList<OfferDto>>>
{
    public ValueTask<Result<IReadOnlyList<OfferDto>>> Handle(ListOffersQuery request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

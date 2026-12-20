// TDD skeleton (E9)
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Promotions.Application.Promos;

public sealed record PromoDto(string Code, string Title, string Sub, string Badge, DateTimeOffset ExpiresAt);

public sealed record ListPromosQuery(Guid UserId, Guid? CityId) : IQuery<Result<IReadOnlyList<PromoDto>>>;

public sealed class ListPromosQueryValidator : AbstractValidator<ListPromosQuery>;

public sealed class ListPromosQueryHandler : IQueryHandler<ListPromosQuery, Result<IReadOnlyList<PromoDto>>>
{
    public ValueTask<Result<IReadOnlyList<PromoDto>>> Handle(ListPromosQuery request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Finance;

public sealed record CourierSettlementsQuery : IQuery<Result<IReadOnlyList<CourierSettlementDto>>>;

public sealed record CourierSettlementDto(Guid Id, DateOnly PeriodStart, DateOnly PeriodEnd,
    long Amount, string Status, DateTimeOffset? PaidAt, string ShebaMasked);

public sealed class CourierSettlementsQueryHandler(ICourierFinanceStore store, ICurrentUser currentUser)
    : IQueryHandler<CourierSettlementsQuery, Result<IReadOnlyList<CourierSettlementDto>>>
{
    public async ValueTask<Result<IReadOnlyList<CourierSettlementDto>>> Handle(
        CourierSettlementsQuery request, CancellationToken cancellationToken)
        => Result<IReadOnlyList<CourierSettlementDto>>.Success(await store.SettlementsAsync(currentUser.UserId, isFleet: false, cancellationToken));
}

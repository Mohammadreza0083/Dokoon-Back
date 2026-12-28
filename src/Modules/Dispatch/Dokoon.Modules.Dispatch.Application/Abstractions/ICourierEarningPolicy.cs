// TDD skeleton (E7)
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Ordering.Contracts;

namespace Dokoon.Modules.Dispatch.Application.Abstractions;


public interface ICourierEarningPolicy
{
    long EarnFor(OrderDispatchInfo order);
    Task<decimal> RateForAsync(Guid courierUserId, CancellationToken ct);
    Task<decimal> RateForAsync(CourierCard? card, CancellationToken ct);
}

using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Finance.Contracts;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Ordering.Contracts;

namespace Dokoon.Modules.Dispatch.Infrastructure;


/// <summary>Reads the current fleet override or platform courier rate. Legacy jobs preserve their original earnings.</summary>
public sealed class DefaultEarningPolicy(IGlobalFinancePolicy finance, ICourierDirectory couriers) : ICourierEarningPolicy
{
    public async Task<decimal> RateForAsync(Guid courierUserId, CancellationToken ct)
        => await RateForAsync(await couriers.CardAsync(courierUserId, ct), ct);

    public async Task<decimal> RateForAsync(CourierCard? card, CancellationToken ct)
        => card?.FleetCommissionRate ?? (await finance.ReadAsync(ct)).CourierCommissionRate;

    public long EarnFor(OrderDispatchInfo order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return order.DeliveryFeeToman + order.CourierRescueDiff;
    }
}

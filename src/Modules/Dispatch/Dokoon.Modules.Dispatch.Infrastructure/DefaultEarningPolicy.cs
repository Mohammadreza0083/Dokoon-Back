using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Ordering.Contracts;

namespace Dokoon.Modules.Dispatch.Infrastructure;


/// <summary>The courier keeps the delivery fee until commissions are decided (open owner decision).</summary>
public sealed class DefaultEarningPolicy : ICourierEarningPolicy
{
    public long EarnFor(OrderDispatchInfo order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return order.DeliveryFeeToman;
    }
}

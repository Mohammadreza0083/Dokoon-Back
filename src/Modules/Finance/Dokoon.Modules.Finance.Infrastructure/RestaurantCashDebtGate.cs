using Dokoon.Modules.Finance.Application;
using Dokoon.Modules.Finance.Contracts;
using Dokoon.Modules.Finance.Domain;
using Dokoon.Modules.Ordering.Contracts;

namespace Dokoon.Modules.Finance.Infrastructure;

public sealed class RestaurantCashDebtGate(RestaurantDebtReader debts, IGlobalFinancePolicy policy) : IRestaurantCashDebtGate
{
    public async Task<bool> BlocksCashAsync(Guid restaurantId, long? capOverride, CancellationToken ct)
    {
        var cap = capOverride ?? (await policy.ReadAsync(ct)).DefaultDebtCap;
        if (cap is null)
        {
            return false;
        }

        var accounts = await debts.ReadAsync(restaurantId, null, ct);
        return CashDebtLimit.BlocksCash(accounts.Sum(account => account.Outstanding), cap);
    }
}

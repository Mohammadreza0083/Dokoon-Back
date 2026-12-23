using Dokoon.Modules.Finance.Application;
using Dokoon.Modules.Finance.Domain;
using Dokoon.Modules.Ordering.Contracts;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Finance.Infrastructure;

public sealed class CashDebtOptions
{
    public long? DefaultCap { get; set; }
}

public sealed class RestaurantCashDebtGate(IFrozenStatementStore statements, IRestaurantFinanceOrders orders,
    IOptions<CashDebtOptions> options, TimeProvider clock) : IRestaurantCashDebtGate
{
    public async Task<bool> BlocksCashAsync(Guid restaurantId, long? capOverride, CancellationToken ct)
    {
        var cap = capOverride ?? options.Value.DefaultCap;
        if (cap is null)
        {
            return false;
        }

        var now = clock.GetUtcNow();
        var debt = await statements.ReadDebtSnapshotAsync(restaurantId, ct);
        var balance = new Dictionary<Guid, long>(debt.CarriedByCity);
        await foreach (var order in orders.StreamAsync(restaurantId, null, now, includeLines: false, ct).WithCancellation(ct))
        {
            if (debt.FinalizedOrders.Contains(order.OrderId))
            {
                continue;
            }

            var amounts = RestaurantAmounts.Calculate(order.ItemsTotal, order.DeliveryFee, order.CustomerPays,
                order.CommissionRate, order.IsCash, order.CashHeldByRestaurant, order.DokoonCourier);
            balance[order.CityId] = balance.GetValueOrDefault(order.CityId) - amounts.Net;
        }

        // City accounts retain their own carries. Moving the restaurant cannot erase debt in an
        // older city, and a positive statement in one city is not an offset in another city.
        return CashDebtLimit.BlocksCash(balance.Values.Sum(value => Math.Max(0, value)), cap);
    }
}

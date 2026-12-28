using Dokoon.SharedKernel;

namespace Dokoon.Modules.Finance.Domain;

public sealed record RestaurantAmounts(long GrossTotal, long CustomerPays, long Commission, long DokoonCourierFee,
    long CashReceivedByRestaurant, long CourierCommission = 0)
{
    public long Net => GrossTotal - Commission - DokoonCourierFee - CashReceivedByRestaurant - CourierCommission;

    public static RestaurantAmounts Calculate(long itemsTotal, long deliveryFee, long customerPays, decimal commissionRate,
        bool cashOrder, long cashHeld, bool dokoonCourier, decimal? courierCommissionRate = null)
    {
        var gross = itemsTotal + deliveryFee;
        var commission = FinanceCommission.Restaurant(itemsTotal, deliveryFee, commissionRate, courierCommissionRate);
        return new RestaurantAmounts(gross, customerPays, commission, dokoonCourier ? deliveryFee : 0,
            cashOrder && !dokoonCourier ? cashHeld : 0, FinanceCommission.OwnCourier(deliveryFee, dokoonCourier, courierCommissionRate));
    }
}

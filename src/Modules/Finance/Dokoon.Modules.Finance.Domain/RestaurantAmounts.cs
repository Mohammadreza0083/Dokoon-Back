using Dokoon.SharedKernel;

namespace Dokoon.Modules.Finance.Domain;

public sealed record RestaurantAmounts(long GrossTotal, long CustomerPays, long Commission, long LoghmechiCourierFee,
    long CashReceivedByRestaurant, long CourierCommission = 0, long CourierRescueDiff = 0)
{
    public long Net => GrossTotal - Commission - LoghmechiCourierFee - CashReceivedByRestaurant - CourierCommission - CourierRescueDiff;

    public static RestaurantAmounts Calculate(long itemsTotal, long deliveryFee, long customerPays, decimal commissionRate,
        bool cashOrder, long cashHeld, bool loghmechiCourier, decimal? courierCommissionRate = null, long courierRescueDiff = 0)
    {
        var gross = itemsTotal + deliveryFee;
        var commission = FinanceCommission.Restaurant(itemsTotal, deliveryFee, commissionRate, courierCommissionRate);
        return new RestaurantAmounts(gross, customerPays, commission, loghmechiCourier ? deliveryFee : 0,
            cashOrder && !loghmechiCourier ? cashHeld : 0, FinanceCommission.OwnCourier(deliveryFee, loghmechiCourier, courierCommissionRate), loghmechiCourier ? courierRescueDiff : 0);
    }
}

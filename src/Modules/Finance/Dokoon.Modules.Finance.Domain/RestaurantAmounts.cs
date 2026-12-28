namespace Dokoon.Modules.Finance.Domain;

public sealed record RestaurantAmounts(long GrossTotal, long CustomerPays, long Commission, long DokoonCourierFee,
    long CashReceivedByRestaurant)
{
    public long Net => GrossTotal - Commission - DokoonCourierFee - CashReceivedByRestaurant;

    public static RestaurantAmounts Calculate(long itemsTotal, long deliveryFee, long customerPays, decimal commissionRate,
        bool cashOrder, long cashHeld, bool dokoonCourier)
    {
        var gross = itemsTotal + deliveryFee;
        var commission = (long)decimal.Floor(gross * commissionRate / 100);
        return new RestaurantAmounts(gross, customerPays, commission, dokoonCourier ? deliveryFee : 0,
            cashOrder && !dokoonCourier ? cashHeld : 0);
    }
}

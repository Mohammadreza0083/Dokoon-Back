namespace Dokoon.Modules.Notifications.Contracts;

public static class NotificationKinds
{
    public const string TicketAnswered = "ticket_answered";
    public const string OrderCourierChanged = "order_courier_changed";
    public const string OrderAccepted = "order_accepted";
    public const string OrderReadyPickup = "order_ready_pickup";
    public const string OrderOnTheWay = "order_on_the_way";
    public const string OrderDelivered = "order_delivered";
    public const string OrderRejected = "order_rejected";
    public const string OrderCanceledByRestaurant = "order_canceled_by_restaurant";
    public const string OrderExpired = "order_expired";
    public const string PaymentRefunded = "payment_refunded";
    public const string RestaurantNewOrder = "restaurant_new_order";
    public const string RestaurantOrderCanceled = "restaurant_order_canceled";
    public const string RestaurantOrderExpired = "restaurant_order_expired";
    public const string CourierDocumentExpiring = "courier_document_expiring";
    public const string ShebaChangeRejected = "sheba_change_rejected";

    public static readonly IReadOnlyList<string> All = Array.AsReadOnly(new string[]
    {
        TicketAnswered,
        OrderCourierChanged,
        OrderAccepted,
        OrderReadyPickup,
        OrderOnTheWay,
        OrderDelivered,
        OrderRejected,
        OrderCanceledByRestaurant,
        OrderExpired,
        PaymentRefunded,
        RestaurantNewOrder,
        RestaurantOrderCanceled,
        RestaurantOrderExpired,
        CourierDocumentExpiring,
        ShebaChangeRejected,
    });
}

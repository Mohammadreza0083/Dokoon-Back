using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Ordering.Application.RestaurantOrders;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Application.Admin;

public sealed record AdminOrderPayment(string State, Guid? PaymentId);
public sealed record AdminOrderMoney(long ItemsTotal, long RestaurantDiscount, long DeliveryFee, long GrossTotal,
    decimal CommissionRate, long Commission, long LoghmechiDiscount, long CustomerPays, long LoghmechiCourierFee,
    long RestaurantShare, long CashHeldByRestaurant, long RestaurantDue, long CourierCommission = 0, long CourierRescueDiff = 0);
public sealed record AdminOrderCourier(Guid Id, string Name, string Phone);
public sealed record AdminTimelineActor(string Kind, string Name);
public sealed record AdminOrderTimeline(string Step, DateTimeOffset At, AdminTimelineActor Actor);
public sealed record AdminOrderCallDto(Guid Id, DateTimeOffset At, string Admin, string Party, string Outcome, string Note);
public sealed record AdminOrderDetail(Guid Id, string Number, DateTimeOffset CreatedAt, AdminNamedEntity Restaurant,
    string CustomerPhone, string Status, string FulfillmentType, string? DeliveryProvider, string PayMethod, long Total,
    AdminOrderPayment Payment, AdminOrderMoney Money, AdminOrderCourier? Courier, IReadOnlyList<AdminOrderTimeline> Timeline,
    IReadOnlyList<AdminOrderCallDto> CallLog, bool CanCancel, string? CancelConsequence, bool CanAssignCourier);

public static class AdminOrderText
{
    public static bool ValidStatus(string status) => Statuses(status).Count > 0;

    public static IReadOnlyCollection<OrderStatus> Statuses(string? status) => status switch
    {
        "AWAIT_PAY" => [OrderStatus.PendingPayment],
        "NEW" => [OrderStatus.Placed],
        "PREPARING" => [OrderStatus.Accepted, OrderStatus.Preparing],
        "READY" => [OrderStatus.Ready],
        "ON_WAY" => [OrderStatus.OnTheWay],
        "DELIVERED" => [OrderStatus.Delivered],
        "CANCELLED" => [OrderStatus.CanceledByAdmin, OrderStatus.CanceledByCustomer, OrderStatus.Expired],
        "REFUSED" => [OrderStatus.Rejected, OrderStatus.PaymentFailed],
        _ => [],
    };

    public static string Status(OrderStatus status) => status switch
    {
        OrderStatus.PendingPayment => "AWAIT_PAY",
        OrderStatus.Placed => "NEW",
        OrderStatus.Accepted or OrderStatus.Preparing => "PREPARING",
        OrderStatus.Ready => "READY",
        OrderStatus.OnTheWay => "ON_WAY",
        OrderStatus.Delivered => "DELIVERED",
        OrderStatus.CanceledByAdmin or OrderStatus.CanceledByCustomer or OrderStatus.Expired => "CANCELLED",
        _ => "REFUSED",
    };

    public static string? Provider(string? courierMode) => courierMode switch
    {
        Order.CourierLoghmechi => "LOGHMECHI",
        Order.CourierOwn => "RESTAURANT",
        _ => null,
    };

    public static string PaymentState(Order order) => order.PaymentStatus switch
    {
        "paid" => "PAID",
        "refunded" => "REFUNDED",
        "failed" when order.Status == OrderStatus.PaymentFailed => "FAILED",
        _ when order.PayMethod == Order.Cash => "CASH",
        _ => "UNKNOWN",
    };
}

public sealed class AdminOrderPresentation(IAdminOrderStore store, IOrderDispatchAdminView dispatch,
    IEnumerable<IOrderManualDispatch> assignments)
{
    public async Task<AdminOrderDetail> DetailAsync(Order order, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(order);
        var calls = await store.CallsAsync(order.Id, ct);
        var canCancel = order.CanCancelByAdmin();
        var consequence = order.PaymentStatus == "paid"
            ? "The verified online payment will be refunded."
            : "No captured online payment is recorded.";
        var restaurant = new AdminNamedEntity(order.RestaurantId, order.RestaurantName);
        var payment = new AdminOrderPayment(AdminOrderText.PaymentState(order), order.PaidPaymentId);
        var courier = order.CourierUserId is { } courierId
            ? new AdminOrderCourier(courierId, order.CourierName ?? string.Empty, RestaurantOrderText.MaskPhone(order.CourierPhone))
            : null;
        var canAssign = await CanAssignAsync(order, ct);
        return new AdminOrderDetail(order.Id, order.Number, order.PlacedAt, restaurant,
            RestaurantOrderText.MaskPhone(order.RecipientPhone), AdminOrderText.Status(order.Status),
            order.Fulfillment.ToUpperInvariant(), AdminOrderText.Provider(order.CourierMode), order.PayMethod.ToUpperInvariant(),
            order.Total, payment, Money(order), courier, Timeline(order),
            calls.Select(call => new AdminOrderCallDto(call.Id, call.At, call.ActorId.ToString(),
                call.Party, call.Outcome, call.Note)).ToArray(), canCancel, canCancel ? consequence : null,
            canAssign);
    }

    private async Task<bool> CanAssignAsync(Order order, CancellationToken ct)
    {
        if (order.Fulfillment != Order.Delivery || order.CourierMode != Order.CourierLoghmechi || !assignments.Any())
        {
            return false;
        }

        if (order.Status == OrderStatus.Ready)
        {
            return true;
        }

        return order.Status == OrderStatus.Preparing
            && (await dispatch.GetAsync([order.Id], ct)).GetValueOrDefault(order.Id)?.Search?.State == "NOT_FOUND";
    }

    public async Task<IReadOnlyList<AdminLiveOrder>> LiveAsync(IReadOnlyList<Order> orders, CancellationToken ct)
    {
        if (orders.Count == 0)
        {
            return [];
        }

        var facts = await dispatch.GetAsync(orders.Select(order => order.Id).ToArray(), ct);
        return orders.Select(order =>
        {
            var stageSince = order.Events.Where(row => row.From != row.To).MaxBy(row => row.At)?.At ?? order.PlacedAt;
            var state = facts.GetValueOrDefault(order.Id);
            return new AdminLiveOrder(order.Id, order.Number, new AdminNamedEntity(order.RestaurantId, order.RestaurantName),
                AdminOrderText.Status(order.Status), order.Fulfillment.ToUpperInvariant(), AdminOrderText.Provider(order.CourierMode),
                stageSince, AdminOrderText.PaymentState(order), state?.Attempts ?? 0, order.Total,
                state?.Assigned ?? order.CourierUserId.HasValue, state?.CustomerUnreachable ?? false,
                order.Fulfillment == Order.Delivery && order.CourierMode == Order.CourierLoghmechi ? state?.Search : null);
        }).ToArray();
    }

    public static AdminOrderMoney Money(Order order)
    {
        var gross = checked(order.ItemsTotal + order.DeliveryFee);
        var commission = order.CourierCommissionRate is null
            ? decimal.ToInt64(decimal.Round(gross * order.CommissionPercent / 100, 0, MidpointRounding.AwayFromZero))
            : FinanceCommission.Restaurant(order.ItemsTotal, order.DeliveryFee, order.CommissionPercent, order.CourierCommissionRate);
        var ownCourierCommission = FinanceCommission.OwnCourier(order.DeliveryFee, order.CourierMode == Order.CourierLoghmechi, order.CourierCommissionRate);
        var courierFee = order.CourierMode == Order.CourierLoghmechi ? order.DeliveryFee : 0;
        var share = checked(gross - commission - courierFee - ownCourierCommission);
        var heldByRestaurant = order.PaymentStatus == Order.CashCollected && order.CourierMode != Order.CourierLoghmechi
            ? order.Total : 0;
        return new AdminOrderMoney(order.ItemsTotal, 0, order.DeliveryFee, gross, order.CommissionPercent, commission,
            order.Discount, order.Total, courierFee, share, heldByRestaurant, checked(share - heldByRestaurant - order.CourierRescueDiff),
            ownCourierCommission, order.CourierRescueDiff);
    }

    private static AdminOrderTimeline[] Timeline(Order order)
        => order.Events.Where(row => row.From != row.To)
            .OrderBy(row => row.At).ThenBy(row => row.Id).Select(row =>
            {
                var stage = row.From is null ? "CREATED" : row.From == OrderStatus.PendingPayment && row.To == OrderStatus.Placed
                    ? "PAID" : row.To == OrderStatus.Accepted ? "ACCEPTED" : AdminOrderText.Status(row.To);
                var actor = new AdminTimelineActor(row.Actor.ToUpperInvariant(), row.Actor);
                return new AdminOrderTimeline(stage, row.At, actor);
            }).ToArray();
}

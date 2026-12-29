using System.Globalization;
using System.Text.Json;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Domain.Orders;

public enum OrderStatus
{
    PendingPayment, Placed, Accepted, Preparing, Ready, OnTheWay, Delivered,
    CanceledByCustomer, Rejected, Expired, PaymentFailed, CanceledByAdmin,
}

public static class OrderStatusText
{
    /// <summary>The contract's UPPER_SNAKE name; the domain enum stays PascalCase.</summary>
    public static string ToContract(this OrderStatus status) => status switch
    {
        OrderStatus.PendingPayment => "PENDING_PAYMENT",
        OrderStatus.Placed => "PLACED",
        OrderStatus.Accepted => "ACCEPTED",
        OrderStatus.Preparing => "PREPARING",
        OrderStatus.Ready => "READY",
        OrderStatus.OnTheWay => "ON_THE_WAY",
        OrderStatus.Delivered => "DELIVERED",
        OrderStatus.CanceledByCustomer => "CANCELED_BY_CUSTOMER",
        OrderStatus.CanceledByAdmin => "REJECTED",
        OrderStatus.Rejected => "REJECTED",
        OrderStatus.Expired => "EXPIRED",
        OrderStatus.PaymentFailed => "PAYMENT_FAILED",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    /// <summary>Terminal states: nothing follows them.</summary>
    public static bool IsTerminal(this OrderStatus status)
        => status is OrderStatus.Delivered or OrderStatus.Rejected or OrderStatus.Expired
            or OrderStatus.CanceledByCustomer or OrderStatus.PaymentFailed or OrderStatus.CanceledByAdmin;
}

public sealed record OrderEvent(Guid Id, Guid OrderId, OrderStatus? From, OrderStatus To, string Actor,
    Guid? ActorUserId, DateTimeOffset At, string? Data);
public sealed record OrderLine(Guid FoodId, string Title, int Qty, long UnitPrice, long Total, IReadOnlyList<OrderOption> Options);
public sealed record OrderOption(Guid Id, string Title, long PriceDelta);
public sealed record OrderAddress(Guid Id, string Title, string FullText, string? Plate, string? Unit, GeoPoint Location, Guid CityId);
public sealed record OrderPlacement(string Number, Guid CustomerUserId, Guid RestaurantId, string RestaurantName,
    GeoPoint RestaurantLocation, decimal CommissionPercent, OrderAddress Address, string RecipientName, string RecipientPhone,
    string RecipientMode, IReadOnlyList<OrderLine> Lines, long ItemsTotal, long DeliveryFee, long Discount, long Total,
    int EtaMin, int EtaMax, string? Note, DateTimeOffset PlacedAt, DateTimeOffset AcceptDeadline,
    string PayMethod = Order.Cash, string Fulfillment = Order.Delivery, DateTimeOffset? PaymentDeadline = null,
    Guid? PromoId = null, string? PromoCode = null, Guid? OrderId = null, string? CourierMode = null, decimal? CourierCommissionRate = null);

/// <summary>
/// B-33. The state machine lives here: only these methods change a status, and each legal transition
/// appends an <see cref="OrderEvent"/> row and raises one integration event for the outbox.
/// </summary>
public sealed class Order : AggregateRoot<Guid>
{
    public const string ActorCustomer = "customer";
    public const string ActorRestaurant = "restaurant";
    public const string ActorSystem = "system";
    public const string ActorCourier = "courier";
    public const string ActorAdmin = "admin";

    // TDD skeleton (E7)
    public const string Delivery = "delivery";
    public const string Pickup = "pickup";
    public const string CourierLoghmechi = "loghmechi";
    public const string CourierOwn = "own";

    public string Fulfillment { get; private set; } = Delivery;
    public string? CourierMode { get; private set; }
    public long CourierRescueDiff { get; private set; }
    public DateTimeOffset? CourierChangedAt { get; private set; }
    public Guid? CourierRescueQuoteId { get; private set; }
    public const string CourierRescueReason = "RESTAURANT_COURIER_UNAVAILABLE";

    public bool CanRequestLoghmechiCourier()
        => Fulfillment == Delivery && CourierMode == CourierOwn
            && Status is OrderStatus.Accepted or OrderStatus.Preparing or OrderStatus.Ready;

    public bool CanShipOwnCourier()
        => Fulfillment == Delivery && CourierMode == CourierOwn
            && Status is OrderStatus.Preparing or OrderStatus.Ready;

    public Result RequestLoghmechiCourier(long difference, DateTimeOffset now, Guid? quoteId = null, string? termsVersion = null)
    {
        if (!CanRequestLoghmechiCourier())
        {
            return OrderingErrors.InvalidTransition;
        }

        if (difference < 0)
        {
            return CommonErrors.BadRequest;
        }

        CourierMode = CourierLoghmechi;
        CourierRescueDiff = difference;
        CourierChangedAt = now;
        CourierRescueQuoteId = quoteId;
        Record(Status, Status, ActorRestaurant, now,
            JsonSerializer.Serialize(new { from = "RESTAURANT", to = "LOGHMECHI", reason = CourierRescueReason, difference, quoteId, termsVersion }));
        Raise(new OrderCourierRequested(Ids.New(), now, Id, RestaurantId, CustomerUserId));
        return Result.Success();
    }

    /// <summary>
    /// The replacement courier will not deliver this order, so the restaurant owes no fee difference for it.
    /// The requested amount stays in the event log.
    /// </summary>
    private void DropCourierRescueCost() => CourierRescueDiff = 0;

    public Result ShipOwnCourier(DateTimeOffset now)
    {
        if (!CanShipOwnCourier())
        {
            return OrderingErrors.InvalidTransition;
        }

        Record(Status, OrderStatus.OnTheWay, ActorRestaurant, now);
        Status = OrderStatus.OnTheWay;
        HandedOverAt = now;
        Step = 3;
        RaiseStatus(now);
        return Result.Success();
    }

    /// <summary>Who keeps the delivery fee (E10): the restaurant for its own courier, Dokoon for its courier, nobody for pickup.</summary>
    public string? DeliveryFeeTo => Fulfillment == Pickup
        ? null
        : CourierMode switch
        {
            CourierOwn => "restaurant",
            CourierLoghmechi => "loghmechi",
            _ => null,
        };

    /// <summary>The restaurant closes a delivery it carried itself: only its own courier, already on the way.</summary>
    public Result DeliverByRestaurant(long? cashCollected, DateTimeOffset now)
    {
        if (Status != OrderStatus.OnTheWay || CourierMode != CourierOwn)
        {
            return OrderingErrors.OrderStateConflict;
        }

        Record(OrderStatus.OnTheWay, OrderStatus.Delivered, ActorRestaurant, now);
        Status = OrderStatus.Delivered;
        DeliveredAt = now;
        ClosedAt = now;
        Step = 4;
        if (cashCollected is { } amount && PayMethod == Cash)
        {
            PaymentStatus = CashCollected;
            RestaurantCashCollected = amount;
        }

        RaiseStatus(now);
        return Result.Success();
    }
    public const string Cash = "cash";
    public const string Online = "online";
    public const string CashDue = "cash_due";
    public const string CashCollected = "cash_collected";
    public const int MaxPrepMinutes = 180;

    private readonly List<OrderLine> _lines = [];
    private readonly List<OrderEvent> _events = [];

    private Order()
    {
    }

    public string Number { get; private set; } = string.Empty;
    public Guid CustomerUserId { get; private set; }
    public Guid RestaurantId { get; private set; }
    public string RestaurantName { get; private set; } = string.Empty;
    public double RestaurantLat { get; private set; }
    public double RestaurantLng { get; private set; }
    public GeoPoint RestaurantLocation => GeoPoint.Create(RestaurantLat, RestaurantLng).Value;
    public decimal CommissionPercent { get; private set; }
    /// <summary>Null identifies an order placed before courier commissions were introduced.</summary>
    public decimal? CourierCommissionRate { get; private set; }
    public OrderStatus Status { get; private set; }
    public int Step { get; private set; }
    public string PayMethod { get; private set; } = Cash;
    public string PaymentStatus { get; private set; } = CashDue;
    public long? RestaurantCashCollected { get; private set; }
    public OrderAddress Address { get; private set; } = null!;
    public IReadOnlyList<OrderLine> Lines => _lines.AsReadOnly();
    public string RecipientName { get; private set; } = string.Empty;
    public string RecipientPhone { get; private set; } = string.Empty;
    public string RecipientMode { get; private set; } = "self";
    public long ItemsTotal { get; private set; }
    public long DeliveryFee { get; private set; }
    public long Discount { get; private set; }
    public Guid? PromoId { get; private set; }
    public string? PromoCode { get; private set; }
    public long Total { get; private set; }
    public int EtaMin { get; private set; }
    public int EtaMax { get; private set; }
    public int? PrepMinutes { get; private set; }
    public DateTimeOffset PlacedAt { get; private set; }
    public DateTimeOffset AcceptDeadline { get; private set; }
    public DateTimeOffset? PaymentDeadline { get; private set; }
    public Guid? PaidPaymentId { get; private set; }
    public DateTimeOffset? AcceptedAt { get; private set; }
    public DateTimeOffset? ReadyAt { get; private set; }
    public DateTimeOffset? HandedOverAt { get; private set; }
    public DateTimeOffset? DeliveredAt { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public string? CancelReasonId { get; private set; }
    public string? CancelText { get; private set; }
    public string? NoCourierChoice { get; private set; }
    public Guid? NoCourierChoiceId { get; private set; }
    public string? RejectReasonId { get; private set; }
    public string? RejectReasonLabel { get; private set; }
    public string? Note { get; private set; }
    public DateTimeOffset? RatedAt { get; private set; }
    public IReadOnlyList<OrderEvent> Events => _events.AsReadOnly();

    public static Order Place(OrderPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(placement);
        if (placement.PayMethod is not (Cash or Online))
        {
            throw new ArgumentException("The payment method must be cash or online.", nameof(placement));
        }

        var online = placement.PayMethod == Online;
        if (online && placement.PaymentDeadline is null)
        {
            throw new ArgumentException("An online order needs a payment deadline.", nameof(placement));
        }

        var order = new Order
        {
            Id = placement.OrderId ?? Ids.New(),
            Number = placement.Number,
            CustomerUserId = placement.CustomerUserId,
            RestaurantId = placement.RestaurantId,
            RestaurantName = placement.RestaurantName,
            RestaurantLat = placement.RestaurantLocation.Lat,
            RestaurantLng = placement.RestaurantLocation.Lng,
            CommissionPercent = placement.CommissionPercent,
            CourierCommissionRate = placement.CourierCommissionRate,
            Address = placement.Address,
            RecipientName = placement.RecipientName,
            RecipientPhone = placement.RecipientPhone,
            RecipientMode = placement.RecipientMode,
            ItemsTotal = placement.ItemsTotal,
            DeliveryFee = placement.DeliveryFee,
            Discount = placement.Discount,
            PromoId = placement.PromoId,
            PromoCode = placement.PromoCode,
            Total = placement.Total,
            EtaMin = placement.EtaMin,
            EtaMax = placement.EtaMax,
            Note = placement.Note,
            PlacedAt = placement.PlacedAt,
            AcceptDeadline = placement.AcceptDeadline,
            Status = online ? OrderStatus.PendingPayment : OrderStatus.Placed,
            Step = 0,
            PayMethod = placement.PayMethod,
            Fulfillment = placement.Fulfillment,
            CourierMode = placement.Fulfillment == Delivery ? placement.CourierMode : null,
            PaymentStatus = online ? "pending" : CashDue,
            PaymentDeadline = online ? placement.PaymentDeadline : null,
        };
        order._lines.AddRange(placement.Lines);
        if (online)
        {
            order.Record(null, OrderStatus.PendingPayment, ActorCustomer, placement.PlacedAt);
            order.Raise(new OrderAwaitingPayment(Ids.New(), placement.PlacedAt, order.Id, order.CustomerUserId));
        }
        else
        {
            order.Record(null, OrderStatus.Placed, ActorCustomer, placement.PlacedAt);
            order.Raise(new OrderPlaced(Ids.New(), placement.PlacedAt, order.Id, order.RestaurantId, order.CustomerUserId));
        }

        return order;
    }

    /// <summary>Accepted and preparing start together (owner decision): two event rows, one status.</summary>
    public Result Accept(int prepMinutes, int routeMinutes, DateTimeOffset now)
    {
        if (Status != OrderStatus.Placed)
        {
            return OrderingErrors.AlreadyAnswered;
        }

        if (now >= AcceptDeadline)
        {
            return OrderingErrors.OrderExpired;
        }

        if (prepMinutes is < 5 or > 120 || routeMinutes < 0)
        {
            return CommonErrors.BadRequest;
        }

        var data = JsonSerializer.Serialize(new { prepMinutes });
        Record(OrderStatus.Placed, OrderStatus.Accepted, ActorRestaurant, now, data);
        Record(OrderStatus.Accepted, OrderStatus.Preparing, ActorRestaurant, now, data);
        Status = OrderStatus.Preparing;
        PrepMinutes = prepMinutes;
        AcceptedAt = now;
        EtaMin = prepMinutes + routeMinutes;
        EtaMax = EtaMin + 10;
        Step = 2;
        RaiseStatus(now, acceptanceStarted: true);
        return Result.Success();
    }

    public Result Extend(int addMinutes, DateTimeOffset now)
    {
        if (Status != OrderStatus.Preparing)
        {
            return OrderingErrors.OrderStateConflict;
        }

        if (addMinutes is < 1 or > 30)
        {
            return CommonErrors.BadRequest;
        }

        if ((PrepMinutes ?? 0) + addMinutes > MaxPrepMinutes)
        {
            return OrderingErrors.PrepTooLong;
        }

        PrepMinutes += addMinutes;
        EtaMin += addMinutes;
        EtaMax += addMinutes;
        Record(OrderStatus.Preparing, OrderStatus.Preparing, ActorRestaurant, now, JsonSerializer.Serialize(new { addMinutes }));
        RaiseStatus(now);
        return Result.Success();
    }

    public Result Reject(string reasonId, string label, DateTimeOffset now)
    {
        if (Status != OrderStatus.Placed)
        {
            return OrderingErrors.AlreadyAnswered;
        }

        // The deadline owns a late answer, the same as for accept.
        if (now >= AcceptDeadline)
        {
            return OrderingErrors.OrderExpired;
        }

        Record(OrderStatus.Placed, OrderStatus.Rejected, ActorRestaurant, now, JsonSerializer.Serialize(new { reasonId }));
        Status = OrderStatus.Rejected;
        RejectReasonId = reasonId;
        RejectReasonLabel = label;
        ClosedAt = now;
        RaiseStatus(now);
        return Result.Success();
    }

    public Result CancelByRestaurant(string reasonId, string label, DateTimeOffset now)
    {
        if (Status != OrderStatus.Preparing)
        {
            return OrderingErrors.OrderStateConflict;
        }

        Record(OrderStatus.Preparing, OrderStatus.Rejected, ActorRestaurant, now, JsonSerializer.Serialize(new { reasonId }));
        Status = OrderStatus.Rejected;
        RejectReasonId = reasonId;
        RejectReasonLabel = label;
        DropCourierRescueCost();
        ClosedAt = now;
        Raise(new OrderCanceled(Ids.New(), now, Id, RestaurantId, CustomerUserId, ActorRestaurant, reasonId));
        return Result.Success();
    }

    public Result ApplyNoCourierChoice(Guid decisionId, string choice, DateTimeOffset now)
    {
        if (NoCourierChoiceId == decisionId && NoCourierChoice == choice)
        {
            return Result.Success();
        }

        if (decisionId == Guid.Empty || NoCourierChoiceId is not null || Fulfillment != Delivery || CourierMode != CourierLoghmechi
            || Status is not (OrderStatus.Preparing or OrderStatus.Ready)
            || choice is not ("PICKUP" or "CANCEL"))
        {
            return new Error("INVALID_TRANSITION", "This order cannot change delivery method or be canceled here.", ErrorKind.Conflict);
        }

        NoCourierChoiceId = decisionId;
        NoCourierChoice = choice;
        DropCourierRescueCost();
        ReleaseCourier(now);
        if (choice == "CANCEL")
        {
            const string reasonId = "no-courier";
            Record(Status, OrderStatus.CanceledByCustomer, ActorCustomer, now);
            Status = OrderStatus.CanceledByCustomer;
            CancelReasonId = reasonId;
            ClosedAt = now;
            Raise(new OrderCanceled(Ids.New(), now, Id, RestaurantId, CustomerUserId, ActorCustomer, reasonId));
            return Result.Success();
        }

        var fee = DeliveryFee;
        DeliveryFee = 0;
        Fulfillment = Pickup;
        CourierMode = null;
        if (PayMethod == Cash)
        {
            Total = Math.Max(0, Total - fee);
        }
        else if (PayMethod == Online && PaymentStatus == "paid" && PaidPaymentId is { } paymentId
            && paymentId != Guid.Empty && fee > 0)
        {
            Raise(new OrderPickupRefundRequested(Ids.New(), now, Id, paymentId, fee));
        }

        Record(Status, Status, ActorCustomer, now);
        RaiseStatus(now);
        return Result.Success();
    }

    public Result MarkReady(DateTimeOffset now) => MarkReady(null, now);

    /// <summary>
    /// Pickup never has a courier; delivery records who carries it (Dokoon's courier or the restaurant's).
    /// Delivery already has a courier snapshot except on legacy orders, where the caller resolves the default.
    /// </summary>
    public Result MarkReady(string? courierMode, DateTimeOffset now)
    {
        if (Status != OrderStatus.Preparing)
        {
            return OrderingErrors.OrderStateConflict;
        }

        if (Fulfillment == Pickup)
        {
            if (courierMode is not null)
            {
                return CommonErrors.BadRequest;
            }

            CourierMode = null;
        }
        else
        {
            if (courierMode is not null && courierMode is not (CourierLoghmechi or CourierOwn))
            {
                return CommonErrors.BadRequest;
            }

            CourierMode ??= courierMode ?? CourierLoghmechi;
        }

        Record(OrderStatus.Preparing, OrderStatus.Ready, ActorRestaurant, now);
        Status = OrderStatus.Ready;
        ReadyAt = now;
        Step = 2;
        RaiseStatus(now);
        return Result.Success();
    }

    public const string StageToRest = "toRest";
    public const string StagePickup = "pickup";
    public const string StageToCust = "toCust";
    public const string StageHandover = "handover";

    public Guid? CourierUserId { get; private set; }
    public string? CourierName { get; private set; }
    public string? CourierPhone { get; private set; }

    /// <summary>The dispatch stage the restaurant sees while the courier is on the order.</summary>
    public string? CourierStage { get; private set; }

    /// <summary>Dispatch assigned a courier: only while the order is being prepared or waiting at the restaurant.</summary>
    public Result AssignCourier(Guid courierUserId, string name, string phone, DateTimeOffset now)
    {
        if (Status is not (OrderStatus.Preparing or OrderStatus.Ready) || Fulfillment == Pickup || courierUserId == Guid.Empty)
        {
            return OrderingErrors.OrderStateConflict;
        }

        if (CourierUserId == courierUserId)
        {
            return Result.Success();
        }

        CourierUserId = courierUserId;
        CourierName = name;
        CourierPhone = phone;
        Record(Status, Status, ActorCourier, now);
        return Result.Success();
    }

    /// <summary>The courier withdrew or the assignment was undone; the order keeps its status.</summary>
    public Result ReleaseCourier(DateTimeOffset now)
    {
        if (CourierUserId is null && CourierName is null && CourierPhone is null && CourierStage is null)
        {
            return Result.Success();
        }

        CourierUserId = null;
        CourierName = null;
        CourierPhone = null;
        CourierStage = null;
        Record(Status, Status, ActorCourier, now);
        return Result.Success();
    }

    /// <summary>Mirrors the dispatch stage for the restaurant's status text; the order status does not move.</summary>
    public Result SetCourierStage(string stage, DateTimeOffset now)
    {
        if (CourierUserId is null)
        {
            return OrderingErrors.CourierNotAssigned;
        }

        if (stage is not (StageToRest or StagePickup or StageToCust or StageHandover))
        {
            return CommonErrors.BadRequest;
        }

        CourierStage = stage;
        return Result.Success();
    }

    /// <summary>The courier took the order from the restaurant: Ready becomes OnTheWay; repeating it is a no-op.</summary>
    public Result PickUpByCourier(DateTimeOffset now)
    {
        if (Status == OrderStatus.OnTheWay)
        {
            return Result.Success();
        }

        if (Status != OrderStatus.Ready)
        {
            return OrderingErrors.OrderStateConflict;
        }

        if (CourierUserId is null)
        {
            return OrderingErrors.CourierNotAssigned;
        }

        Record(OrderStatus.Ready, OrderStatus.OnTheWay, ActorCourier, now);
        Status = OrderStatus.OnTheWay;
        HandedOverAt = now;
        Step = 3;
        RaiseStatus(now);
        return Result.Success();
    }

    /// <summary>
    /// Pickup: the customer took the order, so it is delivered at once. Own courier: the restaurant
    /// sends it without a Dokoon courier. Dokoon courier: only after one is assigned.
    /// </summary>
    public Result HandOver(DateTimeOffset now)
    {
        if (Status != OrderStatus.Ready)
        {
            return OrderingErrors.OrderStateConflict;
        }

        if (Fulfillment == Pickup)
        {
            Record(OrderStatus.Ready, OrderStatus.Delivered, ActorRestaurant, now);
            Status = OrderStatus.Delivered;
            HandedOverAt = now;
            DeliveredAt = now;
            ClosedAt = now;
            Step = 4;
            if (PayMethod == Cash)
            {
                PaymentStatus = CashCollected;
            }

            RaiseStatus(now);
            return Result.Success();
        }

        if (CourierMode != CourierOwn && CourierUserId is null)
        {
            return OrderingErrors.CourierNotAssigned;
        }

        Record(OrderStatus.Ready, OrderStatus.OnTheWay, ActorRestaurant, now);
        Status = OrderStatus.OnTheWay;
        HandedOverAt = now;
        Step = 3;
        RaiseStatus(now);
        return Result.Success();
    }

    public bool CanCancelByAdmin()
        => !Status.IsTerminal() && PaymentStatus != CashCollected;

    public Result CancelByAdmin(Guid actorId, string reason, DateTimeOffset now)
    {
        if (!CanCancelByAdmin())
        {
            return OrderingErrors.CancelNotAllowed;
        }

        const string reasonId = "admin-cancelled";
        _events.Add(new OrderEvent(Ids.New(), Id, Status, OrderStatus.CanceledByAdmin,
            ActorAdmin, actorId, now, JsonSerializer.Serialize(new { reason })));
        Status = OrderStatus.CanceledByAdmin;
        CancelReasonId = reasonId;
        DropCourierRescueCost();
        ClosedAt = now;
        Raise(new OrderCanceled(Ids.New(), now, Id, RestaurantId, CustomerUserId, ActorAdmin, reasonId));
        return Result.Success();
    }

    public Result CancelByCustomer(string reasonId, string? text, DateTimeOffset now)
    {
        if (Status != OrderStatus.Placed)
        {
            return OrderingErrors.CancelNotAllowed;
        }

        Record(OrderStatus.Placed, OrderStatus.CanceledByCustomer, ActorCustomer, now, JsonSerializer.Serialize(new { reasonId }));
        Status = OrderStatus.CanceledByCustomer;
        CancelReasonId = reasonId;
        CancelText = text;
        ClosedAt = now;
        Raise(new OrderCanceled(Ids.New(), now, Id, RestaurantId, CustomerUserId, ActorCustomer, reasonId));
        return Result.Success();
    }

    public Result Expire(DateTimeOffset now)
    {
        if (Status != OrderStatus.Placed || now < AcceptDeadline)
        {
            return OrderingErrors.OrderStateConflict;
        }

        Record(OrderStatus.Placed, OrderStatus.Expired, ActorSystem, now);
        Status = OrderStatus.Expired;
        ClosedAt = now;
        Raise(new OrderExpired(Ids.New(), now, Id, RestaurantId, CustomerUserId));
        return Result.Success();
    }

    /// <summary>Courier delivery (E7); the cash state closes the payment here.</summary>
    public Result Deliver(bool cashCollected, DateTimeOffset now)
    {
        if (Status != OrderStatus.OnTheWay)
        {
            return OrderingErrors.OrderStateConflict;
        }

        Record(OrderStatus.OnTheWay, OrderStatus.Delivered, ActorCourier, now);
        Status = OrderStatus.Delivered;
        DeliveredAt = now;
        ClosedAt = now;
        Step = 4;
        if (cashCollected && PayMethod == Cash)
        {
            PaymentStatus = CashCollected;
        }

        RaiseStatus(now);
        return Result.Success();
    }

    public void MarkRated(int stars, DateTimeOffset now)
    {
        if (stars is < 1 or > 5)
        {
            throw new ArgumentOutOfRangeException(nameof(stars));
        }

        RatedAt = now;
        Raise(new Dokoon.Modules.Ordering.Contracts.OrderRated(Ids.New(), now, RestaurantId, stars));
    }

    /// <summary>The gateway verified the payment before the deadline: the order enters the restaurant queue.</summary>
    public Result MarkPaid(Guid paymentId, TimeSpan acceptTimeout, DateTimeOffset now)
    {
        if (Status != OrderStatus.PendingPayment || PaymentDeadline is not { } deadline || now >= deadline)
        {
            return OrderingErrors.PaymentNotApplicable;
        }

        Record(OrderStatus.PendingPayment, OrderStatus.Placed, ActorSystem, now);
        Status = OrderStatus.Placed;
        PaymentStatus = "paid";
        PaidPaymentId = paymentId;
        AcceptDeadline = now + acceptTimeout;
        Raise(new OrderPlaced(Ids.New(), now, Id, RestaurantId, CustomerUserId));
        return Result.Success();
    }

    /// <summary>A failed attempt keeps the order payable until its deadline.</summary>
    public void MarkPaymentAttemptFailed()
    {
        if (Status == OrderStatus.PendingPayment)
        {
            PaymentStatus = "failed";
        }
    }

    /// <summary>The payment deadline passed: expire it, or close it as failed when the last attempt failed.</summary>
    public Result ExpirePayment(DateTimeOffset now)
    {
        if (Status != OrderStatus.PendingPayment || PaymentDeadline is not { } deadline || now < deadline)
        {
            return OrderingErrors.OrderStateConflict;
        }

        ClosedAt = now;
        if (PaymentStatus == "failed")
        {
            Record(OrderStatus.PendingPayment, OrderStatus.PaymentFailed, ActorSystem, now);
            Status = OrderStatus.PaymentFailed;
            RaiseStatus(now);
            return Result.Success();
        }

        Record(OrderStatus.PendingPayment, OrderStatus.Expired, ActorSystem, now);
        Status = OrderStatus.Expired;
        Raise(new OrderExpired(Ids.New(), now, Id, RestaurantId, CustomerUserId));
        return Result.Success();
    }

    public void MarkRefunded() => PaymentStatus = "refunded";

    /// <summary>A late or second verified payment on an order that can no longer be paid.</summary>
    public void RecordOrphanedPayment(Guid paymentId, long amountToman, DateTimeOffset now)
        => Raise(new OrderPaymentOrphaned(Ids.New(), now, Id, paymentId, amountToman));

    private void Record(OrderStatus? from, OrderStatus to, string actor, DateTimeOffset now, string? data = null)
        => _events.Add(new OrderEvent(Ids.New(), Id, from, to, actor, null, now, data));

    private void RaiseStatus(DateTimeOffset now, bool acceptanceStarted = false)
        => Raise(new OrderStatusChanged(Ids.New(), now, Id, RestaurantId, CustomerUserId, Status.ToContract(), EtaMin, EtaMax)
        {
            AcceptanceStarted = acceptanceStarted,
        });

    public override string ToString()
        => string.Create(CultureInfo.InvariantCulture, $"{Number} ({Status})");
}

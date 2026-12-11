// TDD skeleton (E6)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Domain.Orders;

public enum OrderStatus
{
    PendingPayment, Placed, Accepted, Preparing, Ready, OnTheWay, Delivered,
    CanceledByCustomer, Rejected, Expired, PaymentFailed,
}

public sealed record OrderEvent(Guid Id, Guid OrderId, OrderStatus? From, OrderStatus To, string Actor,
    Guid? ActorUserId, DateTimeOffset At, string? Data);
public sealed record OrderLine(Guid FoodId, string Title, int Qty, long UnitPrice, long Total, IReadOnlyList<OrderOption> Options);
public sealed record OrderOption(Guid Id, string Title, long PriceDelta);
public sealed record OrderAddress(Guid Id, string Title, string FullText, string? Plate, string? Unit, GeoPoint Location, Guid CityId);
public sealed record OrderPlacement(string Number, Guid CustomerUserId, Guid RestaurantId, string RestaurantName,
    GeoPoint RestaurantLocation, decimal CommissionPercent, OrderAddress Address, string RecipientName, string RecipientPhone,
    string RecipientMode, IReadOnlyList<OrderLine> Lines, long ItemsTotal, long DeliveryFee, long Discount, long Total,
    int EtaMin, int EtaMax, string? Note, DateTimeOffset PlacedAt, DateTimeOffset AcceptDeadline);

public sealed class Order : AggregateRoot<Guid>
{
    private Order()
    {
    }

    public OrderStatus Status { get; private set; }
    public int Step { get; private set; }
    public DateTimeOffset AcceptDeadline { get; private set; }
    public IReadOnlyList<OrderEvent> Events => throw new NotImplementedException();

    public static Order Place(OrderPlacement placement) => throw new NotImplementedException();

    public Result Accept(int prepMinutes, int routeMinutes, DateTimeOffset now) => throw new NotImplementedException();
    public Result Extend(int addMinutes, DateTimeOffset now) => throw new NotImplementedException();
    public Result Reject(string reasonId, string label, DateTimeOffset now) => throw new NotImplementedException();
    public Result CancelByRestaurant(string reasonId, string label, DateTimeOffset now) => throw new NotImplementedException();
    public Result MarkReady(DateTimeOffset now) => throw new NotImplementedException();
    public Result HandOver(DateTimeOffset now) => throw new NotImplementedException();
    public Result CancelByCustomer(string reasonId, string? text, DateTimeOffset now) => throw new NotImplementedException();
    public Result Expire(DateTimeOffset now) => throw new NotImplementedException();
    public Result Deliver(bool cashCollected, DateTimeOffset now) => throw new NotImplementedException();
}

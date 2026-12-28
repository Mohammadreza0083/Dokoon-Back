using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Ordering.Tests.Domain;

public sealed class OrderFulfillmentTests
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 12, 8, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Pickup_handover_after_ready_is_delivered()
    {
        var order = PreparingOrder(Order.Pickup);
        order.MarkReady(null, Advance()).IsSuccess.ShouldBeTrue();

        order.HandOver(Advance()).IsSuccess.ShouldBeTrue();

        order.Fulfillment.ShouldBe("pickup");
        order.CourierMode.ShouldBeNull();
        order.Status.ShouldBe(OrderStatus.Delivered);
        order.Step.ShouldBe(4);
        order.PaymentStatus.ShouldBe("cash_collected");
        var handover = order.Events[^1];
        handover.From.ShouldBe(OrderStatus.Ready);
        handover.To.ShouldBe(OrderStatus.Delivered);
        handover.Actor.ShouldBe("restaurant");
    }

    [Fact]
    public void Pickup_ready_with_courier_mode_is_bad_request()
    {
        var order = PreparingOrder(Order.Pickup);

        var result = order.MarkReady(Order.CourierOwn, Advance());

        result.Error.ShouldBe(CommonErrors.BadRequest);
        order.Status.ShouldBe(OrderStatus.Preparing);
        order.CourierMode.ShouldBeNull();
    }

    [Fact]
    public void Own_courier_handover_without_courier_is_on_the_way()
    {
        var order = PreparingOrder(Order.Delivery);
        order.MarkReady(Order.CourierOwn, Advance()).IsSuccess.ShouldBeTrue();

        order.HandOver(Advance()).IsSuccess.ShouldBeTrue();

        order.CourierUserId.ShouldBeNull();
        order.CourierMode.ShouldBe("own");
        order.Status.ShouldBe(OrderStatus.OnTheWay);
        order.Step.ShouldBe(3);
        order.Events[^1].Actor.ShouldBe("restaurant");
    }

    [Fact]
    public void Dokoon_handover_without_courier_is_COURIER_NOT_ASSIGNED()
    {
        var order = PreparingOrder(Order.Delivery);
        order.MarkReady(Order.CourierLoghmechi, Advance()).IsSuccess.ShouldBeTrue();

        order.HandOver(Advance()).Error.Code.ShouldBe("COURIER_NOT_ASSIGNED");

        order.Status.ShouldBe(OrderStatus.Ready);
        order.CourierUserId.ShouldBeNull();
    }

    [Fact]
    public void DeliverByRestaurant_on_own_courier_delivers_and_collects_cash()
    {
        var order = PreparingOrder(Order.Delivery);
        order.MarkReady(Order.CourierOwn, Advance()).IsSuccess.ShouldBeTrue();
        order.HandOver(Advance()).IsSuccess.ShouldBeTrue();
        order.PaymentStatus.ShouldBe("cash_due");

        order.DeliverByRestaurant(12345, Advance()).IsSuccess.ShouldBeTrue();
        order.RestaurantCashCollected.ShouldBe(12345);

        order.Status.ShouldBe(OrderStatus.Delivered);
        order.Step.ShouldBe(4);
        order.PaymentStatus.ShouldBe("cash_collected");
        order.Events[^1].Actor.ShouldBe("restaurant");
    }

    [Fact]
    public void DeliverByRestaurant_on_dokoon_order_is_ORDER_STATE_CONFLICT()
    {
        var order = PreparingOrder(Order.Delivery);
        order.AssignCourier(Ids.New(), "Test Courier", "09121234567", Advance()).IsSuccess.ShouldBeTrue();
        order.MarkReady(Order.CourierLoghmechi, Advance()).IsSuccess.ShouldBeTrue();
        order.HandOver(Advance()).IsSuccess.ShouldBeTrue();
        order.Status.ShouldBe(OrderStatus.OnTheWay);

        order.DeliverByRestaurant(12345, Advance()).Error.Code.ShouldBe("ORDER_STATE_CONFLICT");

        order.Status.ShouldBe(OrderStatus.OnTheWay);
        order.PaymentStatus.ShouldBe("cash_due");
    }

    [Fact]
    public void DeliveryFeeTo_is_restaurant_for_own_and_null_for_pickup()
    {
        var own = PreparingOrder(Order.Delivery);
        var pickup = PreparingOrder(Order.Pickup);
        var dokoon = PreparingOrder(Order.Delivery);
        own.MarkReady(Order.CourierOwn, Advance()).IsSuccess.ShouldBeTrue();
        pickup.MarkReady(null, Advance()).IsSuccess.ShouldBeTrue();
        dokoon.MarkReady(Order.CourierLoghmechi, Advance()).IsSuccess.ShouldBeTrue();

        own.DeliveryFeeTo.ShouldBe("restaurant");
        pickup.DeliveryFeeTo.ShouldBeNull();
        dokoon.DeliveryFeeTo.ShouldBe("loghmechi");
    }

    private Order PreparingOrder(string fulfillment)
    {
        var placedAt = _clock.GetUtcNow();
        var location = GeoPoint.Create(35, 51).Value;
        var deliveryFee = fulfillment == Order.Pickup ? 0L : 20_000L;
        var address = fulfillment == Order.Pickup
            ? null
            : new OrderAddress(Ids.New(), "Home", "Main street 1", null, null, location, Ids.New());
        var order = Order.Place(new OrderPlacement("1001", Ids.New(), Ids.New(), "Kitchen", location, 0,
            address!, "Sara", "09121234567", "self",
            [new OrderLine(Ids.New(), "Pizza", 1, 32_000L, 32_000L, [])], 32_000L, deliveryFee, 0, 32_000L + deliveryFee,
            20, 30, null, placedAt, placedAt.AddMinutes(10), Fulfillment: fulfillment));
        order.Accept(15, fulfillment == Order.Pickup ? 0 : 5, Advance()).IsSuccess.ShouldBeTrue();
        return order;
    }

    private DateTimeOffset Advance()
    {
        _clock.Advance(TimeSpan.FromSeconds(1));
        return _clock.GetUtcNow();
    }
}

using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Finance.Contracts;
using Dokoon.Modules.Ordering.Application.Admin;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;

namespace Dokoon.Modules.Ordering.Tests.Domain;

public sealed class OrderCourierRescueTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rescue_preserves_customer_amount_and_changes_provider_once(bool ready)
    {
        var order = Placed(Order.Delivery, Order.CourierOwn);
        order.Accept(10, 10, Now).IsSuccess.ShouldBeTrue();
        if (ready)
        {
            order.MarkReady(Now).IsSuccess.ShouldBeTrue();
        }

        order.RequestLoghmechiCourier(15_000, Now).IsSuccess.ShouldBeTrue();
        order.CourierMode.ShouldBe(Order.CourierLoghmechi);
        order.CourierRescueDiff.ShouldBe(15_000);
        order.DeliveryFee.ShouldBe(20_000);
        order.Total.ShouldBe(115_000);
        order.Discount.ShouldBe(5_000);
        order.CourierChangedAt.ShouldBe(Now);
        order.RequestLoghmechiCourier(15_000, Now).Error.Code.ShouldBe("INVALID_TRANSITION");
        order.DomainEvents.OfType<OrderCourierRequested>().ShouldHaveSingleItem().OrderId.ShouldBe(order.Id);
        order.Events[^1].Data.ShouldNotBeNull();
        order.Events[^1].Data!.ShouldContain(Order.CourierRescueReason);
    }

    [Theory]
    [InlineData(Order.Pickup, null)]
    [InlineData(Order.Delivery, Order.CourierLoghmechi)]
    public void Rescue_rejects_pickup_or_existing_provider(string fulfillment, string? mode)
    {
        var order = Placed(fulfillment, mode);
        order.Accept(10, 10, Now).IsSuccess.ShouldBeTrue();
        order.RequestLoghmechiCourier(0, Now).Error.Code.ShouldBe("INVALID_TRANSITION");
    }

    [Fact]
    public void Rescue_rejects_placed_and_shipped()
    {
        var order = Placed(Order.Delivery, Order.CourierOwn);
        order.RequestLoghmechiCourier(0, Now).Error.Code.ShouldBe("INVALID_TRANSITION");
        order.Accept(10, 10, Now).IsSuccess.ShouldBeTrue();
        order.MarkReady(Now).IsSuccess.ShouldBeTrue();
        order.HandOver(Now).IsSuccess.ShouldBeTrue();
        order.RequestLoghmechiCourier(0, Now).Error.Code.ShouldBe("INVALID_TRANSITION");
    }

    [Fact]
    public void Admin_money_charges_the_rescue_difference_to_the_restaurant_once()
    {
        var order = Placed(Order.Delivery, Order.CourierOwn);
        order.Accept(10, 10, Now).IsSuccess.ShouldBeTrue();
        order.RequestLoghmechiCourier(15_000, Now).IsSuccess.ShouldBeTrue();

        var money = AdminOrderPresentation.Money(order);

        money.CourierRescueDiff.ShouldBe(15_000);
        money.CustomerPays.ShouldBe(115_000);
        money.RestaurantDue.ShouldBe(money.RestaurantShare - 15_000);
    }

    [Theory]
    [InlineData("customer")]
    [InlineData("admin")]
    [InlineData("restaurant")]
    public void Canceling_a_rescued_order_leaves_no_cost_on_the_restaurant(string by)
    {
        var order = Placed(Order.Delivery, Order.CourierOwn);
        order.Accept(10, 10, Now).IsSuccess.ShouldBeTrue();
        order.RequestLoghmechiCourier(15_000, Now).IsSuccess.ShouldBeTrue();

        var canceled = by switch
        {
            "customer" => order.ApplyNoCourierChoice(Dokoon.SharedKernel.Ids.New(), "CANCEL", Now),
            "admin" => order.CancelByAdmin(Dokoon.SharedKernel.Ids.New(), "No courier was found", Now),
            _ => order.CancelByRestaurant("busy", "Busy", Now),
        };

        canceled.IsSuccess.ShouldBeTrue();
        order.CourierRescueDiff.ShouldBe(0);
        order.CourierChangedAt.ShouldBe(Now);
        order.Total.ShouldBe(115_000);
        var money = AdminOrderPresentation.Money(order);
        money.CourierRescueDiff.ShouldBe(0);
        money.RestaurantDue.ShouldBe(money.RestaurantShare);
    }

    [Theory]
    [InlineData(null, 45_000)]
    [InlineData(30_000, 30_000)]
    public void Rescue_price_never_falls_back_to_the_restaurants_own_courier_fee(int? tierFee, long expected)
    {
        var point = GeoPoint.Create(35, 51).Value;
        CourierFeeTier[]? tiers = tierFee is { } fee ? [new CourierFeeTier(5, fee)] : null;
        var restaurant = new RestaurantCheckoutSnapshot(Ids.New(), Ids.New(), point, true, true, true, 10_000, 0, 20, 30, 10,
            EffectiveCourier: "own", CourierFeeTiers: tiers, LoghmechiBaseFee: 45_000);

        restaurant.LoghmechiFeeAt(point).ShouldBe(expected);
    }

    private static Order Placed(string fulfillment, string? mode)
    {
        var location = GeoPoint.Create(35, 51).Value;
        return Order.Place(new OrderPlacement("1001", Ids.New(), Ids.New(), "Kitchen", location, 10,
            new OrderAddress(Ids.New(), "Home", "Main Street", null, null, location, Ids.New()), "Sam", "09121234567",
            "self", [], 100_000, 20_000, 5_000, 115_000, 20, 30, null, Now, Now.AddMinutes(10),
            Fulfillment: fulfillment, CourierMode: mode));
    }
}

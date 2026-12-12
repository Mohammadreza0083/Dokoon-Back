using Dokoon.Modules.Ordering.Domain.Orders;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Ordering.Tests.Domain;

public sealed class OrderCourierTests
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero));
    private const string CourierName = "Sam";
    private const string CourierPhone = "09120000000";

    [Fact]
    public void AssignCourier_in_preparing_sets_courier_and_records_event()
    {
        var order = Preparing();
        var courier = Ids.New();
        var now = AdvanceClock();
        var previousCount = order.Events.Count;

        order.AssignCourier(courier, CourierName, CourierPhone, now).IsSuccess.ShouldBeTrue();

        order.CourierUserId.ShouldBe(courier);
        order.CourierName.ShouldBe(CourierName);
        order.CourierPhone.ShouldBe(CourierPhone);
        order.Status.ShouldBe(OrderStatus.Preparing);
        var recorded = order.Events.Skip(previousCount).ShouldHaveSingleItem();
        recorded.Actor.ShouldBe("courier");
        recorded.From.ShouldBe(OrderStatus.Preparing);
        recorded.To.ShouldBe(OrderStatus.Preparing);
        recorded.At.ShouldBe(now);
    }

    [Fact]
    public void AssignCourier_in_placed_returns_conflict()
    {
        var order = Placed();

        var result = order.AssignCourier(Ids.New(), CourierName, CourierPhone, AdvanceClock());

        result.IsSuccess.ShouldBeFalse();
        result.Error.Kind.ShouldBe(ErrorKind.Conflict);
        order.CourierUserId.ShouldBeNull();
    }

    [Fact]
    public void PickUpByCourier_moves_ready_to_on_the_way_with_actor_courier()
    {
        var order = ReadyWithCourier();

        order.PickUpByCourier(AdvanceClock()).IsSuccess.ShouldBeTrue();

        order.Status.ShouldBe(OrderStatus.OnTheWay);
        order.Step.ShouldBe(3);
        order.Events[^1].Actor.ShouldBe("courier");
    }

    [Fact]
    public void PickUpByCourier_when_already_on_the_way_is_noop()
    {
        var order = ReadyWithCourier();
        order.PickUpByCourier(AdvanceClock()).IsSuccess.ShouldBeTrue();
        var eventCount = order.Events.Count;
        var domainEventCount = order.DomainEvents.Count;

        order.PickUpByCourier(AdvanceClock()).IsSuccess.ShouldBeTrue();

        order.Status.ShouldBe(OrderStatus.OnTheWay);
        order.Events.Count.ShouldBe(eventCount);
        order.DomainEvents.Count.ShouldBe(domainEventCount);
    }

    [Fact]
    public void PickUpByCourier_in_preparing_returns_ORDER_STATE_CONFLICT()
    {
        var order = Preparing();
        order.AssignCourier(Ids.New(), CourierName, CourierPhone, AdvanceClock()).IsSuccess.ShouldBeTrue();

        var result = order.PickUpByCourier(AdvanceClock());

        result.IsSuccess.ShouldBeFalse();
        result.Error.Code.ShouldBe("ORDER_STATE_CONFLICT");
        order.Status.ShouldBe(OrderStatus.Preparing);
    }

    [Fact]
    public void HandOver_without_courier_returns_COURIER_NOT_ASSIGNED()
    {
        var order = Preparing();
        order.MarkReady(AdvanceClock()).IsSuccess.ShouldBeTrue();

        var result = order.HandOver(AdvanceClock());

        result.IsSuccess.ShouldBeFalse();
        result.Error.Code.ShouldBe("COURIER_NOT_ASSIGNED");
        result.Error.Kind.ShouldBe(ErrorKind.Conflict);
        order.Status.ShouldBe(OrderStatus.Ready);
    }

    [Fact]
    public void ReleaseCourier_clears_courier()
    {
        var order = ReadyWithCourier();
        order.SetCourierStage("pickup", AdvanceClock()).IsSuccess.ShouldBeTrue();

        order.ReleaseCourier(AdvanceClock()).IsSuccess.ShouldBeTrue();

        order.CourierUserId.ShouldBeNull();
        order.CourierName.ShouldBeNull();
        order.CourierPhone.ShouldBeNull();
        order.CourierStage.ShouldBeNull();
    }

    private Order ReadyWithCourier()
    {
        var order = Preparing();
        order.AssignCourier(Ids.New(), CourierName, CourierPhone, AdvanceClock()).IsSuccess.ShouldBeTrue();
        order.MarkReady(AdvanceClock()).IsSuccess.ShouldBeTrue();
        return order;
    }

    private Order Preparing()
    {
        var order = Placed();
        order.Accept(15, 5, AdvanceClock()).IsSuccess.ShouldBeTrue();
        return order;
    }

    private Order Placed()
    {
        var location = GeoPoint.Create(35, 51).Value;
        var now = _clock.GetUtcNow();
        return Order.Place(new OrderPlacement("1001", Ids.New(), Ids.New(), "Kitchen", location, 0,
            new OrderAddress(Ids.New(), "Home", "Main street 1", null, null, location, Ids.New()), "Sara", "09121234567",
            "self", [new OrderLine(Ids.New(), "Pizza", 1, 100_000, 100_000, [])], 100_000, 20_000, 0, 120_000,
            20, 30, null, now, now.AddMinutes(10)));
    }

    private DateTimeOffset AdvanceClock()
    {
        _clock.Advance(TimeSpan.FromSeconds(1));
        return _clock.GetUtcNow();
    }
}

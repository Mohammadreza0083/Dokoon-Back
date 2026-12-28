using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;

namespace Dokoon.Modules.Ordering.Tests.Domain;

public sealed class OrderStateMachineTests
{
    public enum Action { Accept, Extend, Reject, CancelByRestaurant, Ready, Handover, CancelByCustomer, Expire, Deliver }

    public static TheoryData<OrderStatus, Action> Matrix
    {
        get
        {
            var cases = new TheoryData<OrderStatus, Action>();
            foreach (var status in Enum.GetValues<OrderStatus>())
                foreach (var action in Enum.GetValues<Action>())
                    cases.Add(status, action);
            return cases;
        }
    }

    private static readonly DateTimeOffset PlacedAt = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Deadline = PlacedAt.AddMinutes(10);

    [Fact]
    public void Admin_cancellation_is_terminal_auditable_and_raises_the_shared_refund_trigger_once()
    {
        var order = OrderAt(OrderStatus.Ready);
        var actor = Ids.New();
        order.ClearDomainEvents();

        order.CancelByAdmin(actor, "Confirmed cancellation by support", PlacedAt.AddMinutes(2)).IsSuccess.ShouldBeTrue();

        order.Status.ShouldBe(OrderStatus.CanceledByAdmin);
        order.Status.IsTerminal().ShouldBeTrue();
        order.Events[^1].ActorUserId.ShouldBe(actor);
        order.DomainEvents.OfType<OrderCanceled>().Single().By.ShouldBe("admin");
        order.CancelByAdmin(actor, "Repeated cancellation request", PlacedAt.AddMinutes(3)).IsFailure.ShouldBeTrue();
        order.DomainEvents.OfType<OrderCanceled>().Count().ShouldBe(1);
    }

    [Fact]
    public void An_existing_order_keeps_its_courier_when_the_ready_request_names_another_provider()
    {
        var order = OrderAt(OrderStatus.Preparing, Order.CourierOwn);

        order.CourierMode.ShouldBe(Order.CourierOwn);
        order.MarkReady(Order.CourierLoghmechi, PlacedAt.AddMinutes(2)).IsSuccess.ShouldBeTrue();
        order.CourierMode.ShouldBe(Order.CourierOwn);
        order.DeliveryFeeTo.ShouldBe("restaurant");
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public void Only_the_documented_transitions_are_legal(OrderStatus from, Action action)
    {
        var order = OrderAt(from);
        var count = order.Events.Count;
        var previousStep = order.Step;
        order.ClearDomainEvents();
        var now = action == Action.Expire || from == OrderStatus.Expired ? Deadline : PlacedAt.AddMinutes(2);
        (OrderStatus? target, string actor) = (from, action) switch
        {
            (OrderStatus.Placed, Action.Accept) => (OrderStatus.Preparing, "restaurant"),
            (OrderStatus.Placed, Action.Reject) => (OrderStatus.Rejected, "restaurant"),
            (OrderStatus.Placed, Action.CancelByCustomer) => (OrderStatus.CanceledByCustomer, "customer"),
            (OrderStatus.Placed, Action.Expire) => (OrderStatus.Expired, "system"),
            (OrderStatus.Preparing, Action.Extend) => (OrderStatus.Preparing, "restaurant"),
            (OrderStatus.Preparing, Action.CancelByRestaurant) => (OrderStatus.Rejected, "restaurant"),
            (OrderStatus.Preparing, Action.Ready) => (OrderStatus.Ready, "restaurant"),
            (OrderStatus.OnTheWay, Action.Deliver) => (OrderStatus.Delivered, "courier"),
            _ => ((OrderStatus?)null, ""),
        };

        var result = Apply(order, action, now);

        result.IsSuccess.ShouldBe(target.HasValue);
        order.Status.ShouldBe(target ?? from);
        var events = order.Events.Skip(count).ToArray();
        if (target is null)
        {
            result.Error.Code.ShouldBe(action switch
            {
                Action.Accept or Action.Reject => "ALREADY_ANSWERED",
                Action.CancelByCustomer => "CANCEL_NOT_ALLOWED",
                Action.Handover when from == OrderStatus.Ready => "COURIER_NOT_ASSIGNED",
                _ => "ORDER_STATE_CONFLICT",
            });
            events.ShouldBeEmpty();
            order.DomainEvents.ShouldBeEmpty();
            order.Step.ShouldBe(previousStep);
            return;
        }

        if (action == Action.Accept)
        {
            events.Length.ShouldBe(2);
            events[0].From.ShouldBe(OrderStatus.Placed);
            events[0].To.ShouldBe(OrderStatus.Accepted);
            events[1].From.ShouldBe(OrderStatus.Accepted);
            events[1].To.ShouldBe(OrderStatus.Preparing);
        }
        else
        {
            var orderEvent = events.Single();
            orderEvent.From.ShouldBe(from);
            orderEvent.To.ShouldBe(target.Value);
        }
        events.ShouldAllBe(e => e.At == now && e.Actor == actor && e.OrderId == order.Id);
        switch (action)
        {
            case Action.CancelByCustomer:
            case Action.CancelByRestaurant:
                AssertPublished<OrderCanceled>(order, now, e => e.OrderId);
                break;
            case Action.Expire:
                AssertPublished<OrderExpired>(order, now, e => e.OrderId);
                break;
            default:
                AssertPublished<OrderStatusChanged>(order, now, e => e.OrderId);
                break;
        }

        order.Step.ShouldBe(target switch
        {
            OrderStatus.Preparing or OrderStatus.Ready => 2,
            OrderStatus.OnTheWay => 3,
            OrderStatus.Delivered => 4,
            _ => previousStep,
        });
    }

    [Fact]
    public void Placement_records_the_initial_event_and_step()
    {
        var order = OrderAt(OrderStatus.Placed);

        order.Status.ShouldBe(OrderStatus.Placed);
        order.Step.ShouldBe(0);
        order.AcceptDeadline.ShouldBe(Deadline);
        var placed = order.Events.Single();
        placed.From.ShouldBeNull();
        placed.To.ShouldBe(OrderStatus.Placed);
        placed.Actor.ShouldBe("customer");
        placed.At.ShouldBe(PlacedAt);
        AssertPublished<OrderPlaced>(order, PlacedAt, e => e.OrderId);
    }

    [Fact]
    public void At_the_deadline_accept_fails_and_expiry_succeeds()
    {
        var order = OrderAt(OrderStatus.Placed);

        order.Expire(Deadline.AddTicks(-1)).IsSuccess.ShouldBeFalse();
        order.Accept(15, 5, Deadline).Error.Code.ShouldBe("ORDER_EXPIRED");
        order.Expire(Deadline).IsSuccess.ShouldBeTrue();
    }

    private static void AssertPublished<T>(Order order, DateTimeOffset now, Func<T, Guid> orderId) where T : IDomainEvent
    {
        var published = order.DomainEvents.OfType<T>().Single();
        orderId(published).ShouldBe(order.Id);
        published.OccurredAt.ShouldBe(now);
    }

    private static Result Apply(Order order, Action action, DateTimeOffset now) => action switch
    {
        Action.Accept => order.Accept(15, 5, now),
        Action.Extend => order.Extend(10, now),
        Action.Reject => order.Reject("busy", "Busy", now),
        Action.CancelByRestaurant => order.CancelByRestaurant("busy", "Busy", now),
        Action.Ready => order.MarkReady(now),
        Action.Handover => order.HandOver(now),
        Action.CancelByCustomer => order.CancelByCustomer("mistake", null, now),
        Action.Expire => order.Expire(now),
        Action.Deliver => order.Deliver(true, now),
        _ => throw new ArgumentOutOfRangeException(nameof(action)),
    };

    private static Order OrderAt(OrderStatus status, string? courierMode = null)
    {
        var location = GeoPoint.Create(35, 51).Value;
        var order = Order.Place(new OrderPlacement("1001", Ids.New(), Ids.New(), "Kitchen", location, 0,
            new OrderAddress(Ids.New(), "Home", "Main street 1", null, null, location, Ids.New()), "Sara", "09121234567",
            "self", [new OrderLine(Ids.New(), "Pizza", 1, 100_000, 100_000, [])], 100_000, 20_000, 0, 120_000,
            20, 30, null, PlacedAt, Deadline, CourierMode: courierMode));
        var now = PlacedAt.AddSeconds(1);
        if (status is OrderStatus.Preparing or OrderStatus.Ready or OrderStatus.OnTheWay or OrderStatus.Delivered)
            order.Accept(15, 5, now).IsSuccess.ShouldBeTrue();
        if (status is OrderStatus.Ready or OrderStatus.OnTheWay or OrderStatus.Delivered)
            order.MarkReady(now.AddSeconds(1)).IsSuccess.ShouldBeTrue();
        if (status is OrderStatus.OnTheWay or OrderStatus.Delivered)
        {
            // Historical fixtures exercise handover to populate the transit timestamps and events.
            var courier = typeof(Order).GetProperty(nameof(Order.CourierUserId))!;
            courier.SetValue(order, Dokoon.SharedKernel.Ids.New());
            order.HandOver(now.AddSeconds(2)).IsSuccess.ShouldBeTrue();
            courier.SetValue(order, null);
        }
        if (status == OrderStatus.Delivered)
            order.Deliver(true, now.AddSeconds(3)).IsSuccess.ShouldBeTrue();
        if (status == OrderStatus.Rejected)
            order.Reject("busy", "Busy", now).IsSuccess.ShouldBeTrue();
        if (status == OrderStatus.CanceledByCustomer)
            order.CancelByCustomer("mistake", null, now).IsSuccess.ShouldBeTrue();
        if (status == OrderStatus.CanceledByAdmin)
            order.CancelByAdmin(Ids.New(), "Confirmed cancellation by support", now).IsSuccess.ShouldBeTrue();
        if (status == OrderStatus.Expired)
            order.Expire(Deadline).IsSuccess.ShouldBeTrue();

        // These persisted states cannot be reached through an E6 transition.
        if (status is OrderStatus.PendingPayment or OrderStatus.PaymentFailed or OrderStatus.Accepted)
        {
            typeof(Order).GetProperty(nameof(Order.Status))!.SetValue(order, status);
            typeof(Order).GetProperty(nameof(Order.Step))!.SetValue(order, status == OrderStatus.Accepted ? 1 : 0);
        }

        order.Status.ShouldBe(status);
        return order;
    }
}

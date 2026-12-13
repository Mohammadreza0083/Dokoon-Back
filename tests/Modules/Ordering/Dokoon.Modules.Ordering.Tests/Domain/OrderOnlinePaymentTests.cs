using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;

namespace Dokoon.Modules.Ordering.Tests.Domain;

public sealed class OrderOnlinePaymentTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Deadline = Now.AddMinutes(15);
    private static readonly TimeSpan AcceptTimeout = TimeSpan.FromMinutes(10);

    [Fact]
    public void Place_online_is_pending_payment_and_raises_OrderAwaitingPayment_not_OrderPlaced()
    {
        var order = Place();

        order.Status.ShouldBe(OrderStatus.PendingPayment);
        order.PaymentStatus.ShouldBe("pending");
        order.PaymentDeadline.ShouldBe(Deadline);
        order.Step.ShouldBe(0);
        var awaiting = order.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<OrderAwaitingPayment>();
        awaiting.OrderId.ShouldBe(order.Id);
        awaiting.CustomerUserId.ShouldBe(order.CustomerUserId);
    }

    [Fact]
    public void MarkPaid_before_deadline_places_and_sets_accept_deadline_from_paid_time()
    {
        var order = Place();
        order.ClearDomainEvents();
        var paymentId = Ids.New();
        var paidAt = Now.AddMinutes(4);

        order.MarkPaid(paymentId, AcceptTimeout, paidAt).IsSuccess.ShouldBeTrue();

        order.Status.ShouldBe(OrderStatus.Placed);
        order.PaymentStatus.ShouldBe("paid");
        order.PaidPaymentId.ShouldBe(paymentId);
        order.AcceptDeadline.ShouldBe(paidAt + AcceptTimeout);
        order.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<OrderPlaced>().OccurredAt.ShouldBe(paidAt);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void MarkPaid_after_deadline_returns_PAYMENT_NOT_APPLICABLE(int secondsAfterDeadline)
    {
        var order = Place();
        order.ClearDomainEvents();

        order.MarkPaid(Ids.New(), AcceptTimeout, Deadline.AddSeconds(secondsAfterDeadline))
            .Error.Code.ShouldBe("PAYMENT_NOT_APPLICABLE");
        order.PaidPaymentId.ShouldBeNull();
        order.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void MarkPaid_twice_returns_PAYMENT_NOT_APPLICABLE()
    {
        var order = Place();
        var firstPayment = Ids.New();
        order.MarkPaid(firstPayment, AcceptTimeout, Now.AddMinutes(1)).IsSuccess.ShouldBeTrue();
        order.ClearDomainEvents();

        order.MarkPaid(Ids.New(), AcceptTimeout, Now.AddMinutes(2)).Error.Code.ShouldBe("PAYMENT_NOT_APPLICABLE");
        order.PaidPaymentId.ShouldBe(firstPayment);
        order.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void ExpirePayment_without_failure_is_EXPIRED()
    {
        var order = Place();
        order.ClearDomainEvents();

        order.ExpirePayment(Deadline).IsSuccess.ShouldBeTrue();

        order.Status.ShouldBe(OrderStatus.Expired);
        order.PaymentStatus.ShouldBe("pending");
        order.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<OrderExpired>();
    }

    [Fact]
    public void ExpirePayment_after_failed_attempt_is_PAYMENT_FAILED()
    {
        var order = Place();
        order.MarkPaymentAttemptFailed();
        order.ClearDomainEvents();

        order.ExpirePayment(Deadline).IsSuccess.ShouldBeTrue();

        order.Status.ShouldBe(OrderStatus.PaymentFailed);
        order.PaymentStatus.ShouldBe("failed");
        order.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<OrderStatusChanged>().Status.ShouldBe("PAYMENT_FAILED");
    }

    [Fact]
    public void MarkPaymentAttemptFailed_keeps_pending_payment()
    {
        var order = Place();

        order.MarkPaymentAttemptFailed();

        order.Status.ShouldBe(OrderStatus.PendingPayment);
        order.PaymentStatus.ShouldBe("failed");
    }

    private static Order Place()
    {
        var point = GeoPoint.Create(35, 51).Value;
        return Order.Place(new OrderPlacement("1001", Ids.New(), Ids.New(), "Test Kitchen",
            point, 0, new OrderAddress(Ids.New(), "Home", "Test Street", null, null, point, Ids.New()),
            "Test Customer", "09120000000", "self", [new OrderLine(Ids.New(), "Meal", 1, 100, 100, [])],
            100, 20, 0, 120, 20, 30, null, Now, Now.AddMinutes(10), "online", PaymentDeadline: Deadline));
    }
}

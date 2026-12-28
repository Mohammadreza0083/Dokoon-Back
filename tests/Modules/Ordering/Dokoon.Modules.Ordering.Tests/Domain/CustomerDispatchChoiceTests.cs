using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Tests.Domain;

public sealed class CustomerDispatchChoiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 8, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(Order.Cash, 100_000L, false, 0L)]
    [InlineData(Order.Online, 120_000L, true, 0L)]
    [InlineData(Order.Cash, 90_000L, false, 10_000L)]
    [InlineData(Order.Online, 110_000L, true, 10_000L)]
    public void Pickup_only_reduces_cash_due_and_requests_a_paid_online_refund_once(string method, long total, bool online, long discount)
    {
        var payment = Ids.New();
        var order = ReadyOrder(method, payment, discount);
        var promoId = order.PromoId;
        var choice = Ids.New();
        order.ApplyNoCourierChoice(choice, "PICKUP", Now.AddMinutes(5)).IsSuccess.ShouldBeTrue();
        order.ApplyNoCourierChoice(choice, "PICKUP", Now.AddMinutes(6)).IsSuccess.ShouldBeTrue();

        order.Fulfillment.ShouldBe(Order.Pickup);
        order.CourierMode.ShouldBeNull();
        order.DeliveryFee.ShouldBe(0);
        order.Total.ShouldBe(total);
        order.Discount.ShouldBe(discount);
        order.PromoId.ShouldBe(promoId);
        order.PromoCode.ShouldBe(discount > 0 ? "FIXTURE" : null);

        var events = order.DomainEvents.OfType<OrderPickupRefundRequested>();
        if (online)
        {
            var requested = events.ShouldHaveSingleItem();
            requested.PaymentId.ShouldBe(payment);
            requested.AmountToman.ShouldBe(20_000);
        }
        else
        {
            events.ShouldBeEmpty();
        }
    }

    [Fact]
    public void Cancel_after_failed_dispatch_emits_one_cancellation_for_the_same_choice()
    {
        var order = ReadyOrder(Order.Online, Ids.New());
        var choice = Ids.New();

        order.ApplyNoCourierChoice(choice, "CANCEL", Now.AddMinutes(5)).IsSuccess.ShouldBeTrue();
        order.ApplyNoCourierChoice(choice, "CANCEL", Now.AddMinutes(6)).IsSuccess.ShouldBeTrue();

        order.Status.ShouldBe(OrderStatus.CanceledByCustomer);
        order.DomainEvents.OfType<OrderCanceled>().ShouldHaveSingleItem().ReasonId.ShouldBe("no-courier");
    }

    private static Order ReadyOrder(string method, Guid paymentId, long discount = 0)
    {
        var location = GeoPoint.Create(35, 51).Value;
        var order = Order.Place(new OrderPlacement("90375001", Ids.New(), Ids.New(), "Kitchen", location, 12m,
            new OrderAddress(Ids.New(), "Home", "Example Street", null, null, location, Ids.New()), "Recipient",
            "09125432110", "self", [new OrderLine(Ids.New(), "Pizza", 1, 100_000, 100_000, [])], 100_000L,
            20_000L, discount, 120_000L - discount, 20, 30, null, Now, Now.AddMinutes(5), PayMethod: method,
            PaymentDeadline: Now.AddMinutes(10), PromoId: discount > 0 ? Ids.New() : null, PromoCode: discount > 0 ? "FIXTURE" : null));
        if (method == Order.Online)
        {
            order.MarkPaid(paymentId, TimeSpan.FromMinutes(5), Now.AddSeconds(1)).IsSuccess.ShouldBeTrue();
        }

        order.Accept(20, 10, Now.AddMinutes(1)).IsSuccess.ShouldBeTrue();
        order.MarkReady(Order.CourierLoghmechi, Now.AddMinutes(2)).IsSuccess.ShouldBeTrue();
        order.ClearDomainEvents();
        return order;
    }
}

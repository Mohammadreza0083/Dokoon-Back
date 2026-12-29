using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Payments.Tests;

public sealed class PaymentTests
{
    private const long AmountToman = 123_457;
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 12, 8, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Matching_rial_amount_succeeds_and_raises_payment_succeeded()
    {
        var orderId = Ids.New();
        var payment = Initiate(orderId);
        _clock.Advance(TimeSpan.FromMinutes(1));

        var result = payment.Succeed(new GatewayVerification(true, 1_234_570, "test-ref", "123456******7890"), _clock.GetUtcNow());

        result.IsSuccess.ShouldBeTrue();
        payment.Status.ShouldBe(PaymentStatus.Succeeded);
        payment.RefNumber.ShouldBe("test-ref");
        payment.CardMask.ShouldBe("123456******7890");
        var published = payment.DomainEvents.OfType<PaymentSucceeded>().ShouldHaveSingleItem();
        published.PaymentId.ShouldBe(payment.Id);
        published.OrderId.ShouldBe(orderId);
        published.AmountToman.ShouldBe(AmountToman);
        published.Provider.ShouldBe("zibal");
        published.OccurredAt.ShouldBe(_clock.GetUtcNow());
        payment.DomainEvents.OfType<PaymentFailed>().ShouldBeEmpty();
    }

    [Fact]
    public void Smaller_rial_amount_fails_with_amount_mismatch()
    {
        var orderId = Ids.New();
        var payment = Initiate(orderId);

        var result = payment.Succeed(new GatewayVerification(true, 1_234_569, null, null), _clock.GetUtcNow());

        result.IsSuccess.ShouldBeFalse();
        payment.Status.ShouldBe(PaymentStatus.Failed);
        var published = payment.DomainEvents.OfType<PaymentFailed>().ShouldHaveSingleItem();
        published.PaymentId.ShouldBe(payment.Id);
        published.OrderId.ShouldBe(orderId);
        published.Reason.ShouldBe("amount_mismatch");
        payment.DomainEvents.OfType<PaymentSucceeded>().ShouldBeEmpty();
    }

    [Fact]
    public void Succeed_again_preserves_the_original_payment_and_raises_no_event()
    {
        var payment = Initiate(Ids.New());
        payment.Succeed(new GatewayVerification(true, 1_234_570, "first-ref", null), _clock.GetUtcNow()).IsSuccess.ShouldBeTrue();
        payment.ClearDomainEvents();
        _clock.Advance(TimeSpan.FromMinutes(1));

        payment.Succeed(new GatewayVerification(true, 1_234_570, "second-ref", null), _clock.GetUtcNow());

        payment.Status.ShouldBe(PaymentStatus.Succeeded);
        payment.RefNumber.ShouldBe("first-ref");
        payment.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Debt_payment_only_raises_restaurant_debt_paid()
    {
        var restaurantId = Ids.New();
        var now = _clock.GetUtcNow();
        var payment = Payment.InitiateDebt(restaurantId, Ids.New(), AmountToman, "zibal", "restaurant-web", now.AddMinutes(15), now);

        payment.OrderId.ShouldBeNull();
        payment.RestaurantId.ShouldBe(restaurantId);
        payment.Purpose.ShouldBe("restaurant_debt");
        payment.Succeed(new GatewayVerification(true, 1_234_570, "test-ref", null), now).IsSuccess.ShouldBeTrue();
        var paid = payment.DomainEvents.OfType<RestaurantDebtPaid>().ShouldHaveSingleItem();
        paid.RestaurantId.ShouldBe(restaurantId);
        payment.DomainEvents.OfType<PaymentSucceeded>().ShouldBeEmpty();
    }

    [Fact]
    public void Failed_debt_payment_raises_no_order_events()
    {
        var now = _clock.GetUtcNow();
        var payment = Payment.InitiateDebt(Ids.New(), Ids.New(), AmountToman, "zibal", "restaurant-android", now.AddMinutes(15), now);
        payment.Succeed(new GatewayVerification(true, 1_234_569, null, null), now).IsSuccess.ShouldBeFalse();
        payment.DomainEvents.ShouldBeEmpty();
    }

    private Payment Initiate(Guid orderId)
    {
        var now = _clock.GetUtcNow();
        var payment = Payment.Initiate(orderId, Ids.New(), AmountToman, "zibal", now.AddMinutes(15), now);
        payment.Attach("4180275319");
        return payment;
    }
}

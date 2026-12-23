using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Domain.Refunds;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Tests;

public sealed class RefundTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 8, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(120, 0, 20, true, 20)]
    [InlineData(120, 20, 20, true, 0)]
    [InlineData(120, 20, 120, false, 100)]
    [InlineData(120, 120, 120, false, 0)]
    [InlineData(120, 0, 121, true, 0)]
    [InlineData(120, 0, -1, true, 0)]
    [InlineData(120, 0, 50, false, 0)]
    public void Reservations_never_duplicate_pickup_or_exceed_the_payment(long paid, long reserved,
        long requested, bool pickup, long expected)
        => Refund.ReservableAmount(paid, reserved, requested, pickup).ShouldBe(expected);

    [Theory]
    [InlineData(4)]
    [InlineData(64)]
    public void Complete_moves_a_manual_refund_to_succeeded_and_raises_payment_refunded(int referenceLength)
    {
        var paymentId = Ids.New();
        var orderId = Ids.New();
        var completedAt = Now.AddMinutes(2);
        var refund = ManualRefund(paymentId, orderId);

        var result = refund.Complete(new string('R', referenceLength), Ids.New(), completedAt);

        result.IsSuccess.ShouldBeTrue();
        refund.Status.ShouldBe(RefundStatus.Succeeded);
        var refunded = refund.DomainEvents.OfType<PaymentRefunded>().ShouldHaveSingleItem();
        refunded.PaymentId.ShouldBe(paymentId);
        refunded.OrderId.ShouldBe(orderId);
        refunded.AmountToman.ShouldBe(125_000L);
        refunded.OccurredAt.ShouldBe(completedAt);
    }

    [Fact]
    public void Completing_the_same_refund_twice_returns_a_conflict_without_raising_another_event()
    {
        var refund = ManualRefund(Ids.New(), Ids.New());
        var adminId = Ids.New();
        refund.Complete("REF1", adminId, Now.AddMinutes(2)).IsSuccess.ShouldBeTrue();
        var originalEvent = refund.DomainEvents.OfType<PaymentRefunded>().ShouldHaveSingleItem();

        var second = refund.Complete("REF2", adminId, Now.AddMinutes(3));

        second.IsFailure.ShouldBeTrue();
        second.Error.Code.ShouldBe("REFUND_STATE_CONFLICT");
        refund.Status.ShouldBe(RefundStatus.Succeeded);
        refund.DomainEvents.OfType<PaymentRefunded>().ShouldHaveSingleItem().ShouldBe(originalEvent);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(65)]
    public void Complete_rejects_bank_references_outside_the_allowed_length(int referenceLength)
    {
        var refund = ManualRefund(Ids.New(), Ids.New());

        var result = refund.Complete(new string('R', referenceLength), Ids.New(), Now.AddMinutes(2));

        result.IsFailure.ShouldBeTrue();
        result.Error.Kind.ShouldBe(ErrorKind.Validation);
        refund.Status.ShouldBe(RefundStatus.ManualRequired);
        refund.DomainEvents.OfType<PaymentRefunded>().ShouldBeEmpty();
    }

    private static Refund ManualRefund(Guid paymentId, Guid orderId)
    {
        var refund = Refund.Request(paymentId, orderId, 125_000L, "rejected", Now);
        refund.RequireManual(Now.AddMinutes(1));
        refund.ClearDomainEvents();
        return refund;
    }
}

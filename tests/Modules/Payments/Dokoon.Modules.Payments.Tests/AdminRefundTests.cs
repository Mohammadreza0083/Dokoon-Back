using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Domain.Refunds;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Tests;

public sealed class AdminRefundTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 8, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, 550_000, false, null)]
    [InlineData(0, 200_000, true, null)]
    [InlineData(200_000, 350_000, false, null)]
    [InlineData(0, 550_001, true, "REFUND_EXCEEDS")]
    [InlineData(200_000, 350_001, true, "REFUND_EXCEEDS")]
    [InlineData(550_000, 1, true, "REFUND_EXCEEDS")]
    [InlineData(0, 200_000, false, "GATEWAY_NO_PARTIAL")]
    public void Admin_refund_respects_the_remainder_and_the_partial_capability(long reserved, long amount, bool partial, string? error)
    {
        var payment = Paid(550_000);

        var result = Refund.RequestByAdmin(payment, reserved, amount, partial, Now);

        if (error is not null)
        {
            result.IsFailure.ShouldBeTrue();
            result.Error.Code.ShouldBe(error);
            return;
        }

        result.Value.AmountToman.ShouldBe(amount);
        result.Value.PaymentId.ShouldBe(payment.Id);
        result.Value.Status.ShouldBe(RefundStatus.Pending);
    }

    [Fact]
    public void Two_partial_refunds_of_one_payment_have_different_reasons()
    {
        var payment = Paid(100);
        Refund.RequestByAdmin(payment, 0, 10, true, Now).Value.Reason
            .ShouldNotBe(Refund.RequestByAdmin(payment, 10, 10, true, Now).Value.Reason);
    }

    [Fact]
    public void An_unverified_payment_cannot_be_refunded()
    {
        var payment = Payment.Initiate(Ids.New(), Ids.New(), 100, "zibal", Now.AddMinutes(15), Now);
        Refund.RequestByAdmin(payment, 0, 100, true, Now).Error.Code.ShouldBe("NOT_REFUNDABLE");
    }

    // Gross totals, rate and commission come from the frontend contract/finance-examples.json rows.
    [Theory]
    [InlineData(550_000, 0, 66_000)]
    [InlineData(500_000, 0, 60_000)]
    [InlineData(550_000, 50_000, 60_000)]
    [InlineData(550_000, 549_999, 0)]
    [InlineData(550_000, 550_000, 0)]
    [InlineData(500_000, 9, 59_998)]
    public void Commission_is_recomputed_on_the_remaining_gross_total(long gross, long refunded, long commission)
        => Refund.CommissionAfter(gross, refunded, 12m).ShouldBe(commission);

    private static Payment Paid(long amount)
    {
        var payment = Payment.Initiate(Ids.New(), Ids.New(), amount, "zibal", Now.AddMinutes(15), Now);
        payment.Attach("1");
        payment.Succeed(new GatewayVerification(true, amount * 10, "REF1", null), Now).IsSuccess.ShouldBeTrue();
        return payment;
    }
}

using Dokoon.Modules.Dispatch.Domain.Finance;

namespace Dokoon.Modules.Dispatch.Tests;

public sealed class CourierStatementTests
{
    private static readonly DateOnly Start = new(2026, 12, 12);
    private static readonly SettlementPeriod Period = SettlementPeriod.Containing(Start);
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Freeze_captures_cash_and_earnings_and_confirmation_is_idempotent()
    {
        var city = Ids.New();
        var fleet = Ids.New();
        var actor = Ids.New();
        var statement = CourierSettlement.Freeze(fleet, true, city, Period, actor, Now, "Period closed",
            [new(Ids.New(), 100, 40), new(Ids.New(), 80, 0)]).Value;

        statement.Id.ShouldNotBe(Guid.Empty);
        statement.CityId.ShouldBe(city);
        statement.PeriodStart.ShouldBe(Start);
        statement.PeriodEnd.ShouldBe(new DateOnly(2026, 12, 21));
        statement.BeneficiaryId.ShouldBe(fleet);
        statement.Earnings.ShouldBe(180L);
        statement.CashCollected.ShouldBe(40L);
        statement.Amount.ShouldBe(140L);
        statement.DeliveryCount.ShouldBe(2);

        statement.ConfirmPaid(actor, Now.AddHours(1), "Recorded externally").IsSuccess.ShouldBeTrue();
        statement.ConfirmPaid(Ids.New(), Now.AddHours(2), "Repeated confirmation").IsSuccess.ShouldBeTrue();
        statement.PaidAt.ShouldBe(Now.AddHours(1));
        statement.PaidBy.ShouldBe(actor);
        statement.Amount.ShouldBe(140L);
    }

    [Fact]
    public void Legacy_and_nonpositive_statements_cannot_be_confirmed()
    {
        var actor = Ids.New();
        var legacy = CourierSettlement.Pending(Ids.New(), false, Start, 50, "0000");
        legacy.ConfirmPaid(actor, Now, "Attempted confirmation").Error.Code.ShouldBe("STATEMENT_NOT_PAYABLE");

        var statement = CourierSettlement.Freeze(Ids.New(), false, Ids.New(), Period, actor, Now, "Period closed",
            [new(Ids.New(), 40, 50)]).Value;
        statement.ConfirmPaid(actor, Now, "Attempted confirmation").Error.Code.ShouldBe("STATEMENT_NOT_PAYABLE");
        statement.PaidAt.ShouldBeNull();
        statement.Amount.ShouldBe(-10L);
    }

    [Theory]
    [InlineData(false, 49_999_999, true)]
    [InlineData(true, 49_999_999, true)]
    [InlineData(false, 50_000_000, false)]
    [InlineData(true, 50_000_000, false)]
    public void Payout_threshold_is_inclusive_for_both_beneficiaries(bool fleet, long amount, bool paid)
    {
        var actor = Ids.New();
        var statement = CourierSettlement.Freeze(Ids.New(), fleet, Ids.New(), Period, actor, Now, "Period closed",
            [new(Ids.New(), amount, 0)]).Value;
        statement.ConfirmPaid(actor, Now, "Confirmed bank transfer").IsSuccess.ShouldBeTrue();
        (statement.PaidAt is not null).ShouldBe(paid);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Disabled_first_approver_is_replaced_then_only_a_different_actor_can_pay(bool fleet)
    {
        var first = Ids.New();
        var second = Ids.New();
        var third = Ids.New();
        var statement = CourierSettlement.Freeze(Ids.New(), fleet, Ids.New(), Period, first, Now,
            "Period closed", [new(Ids.New(), 50_000_001, 1)]).Value;
        statement.ConfirmPaid(first, Now, "First approval").IsSuccess.ShouldBeTrue();
        statement.ConfirmPaid(first, Now.AddMinutes(1), "Same actor", validFirstApprover: first)
            .Error.Code.ShouldBe("SECOND_APPROVER_REQUIRED");
        statement.ConfirmPaid(second, Now.AddMinutes(2), "Replacement first approval").IsSuccess.ShouldBeTrue();
        statement.PaidAt.ShouldBeNull();
        statement.FirstApprovedBy.ShouldBe(second);
        statement.ConfirmPaid(third, Now.AddMinutes(3), "Second approval", validFirstApprover: second)
            .IsSuccess.ShouldBeTrue();
        statement.FirstApprovedBy.ShouldBe(second);
        statement.FirstApprovalReason.ShouldBe("Replacement first approval");
        statement.PaidBy.ShouldBe(third);
        statement.ConfirmationReason.ShouldBe("Second approval");
        statement.ConfirmPaid(Ids.New(), Now.AddMinutes(4), "Repeated approval").IsSuccess.ShouldBeTrue();
        statement.PaidBy.ShouldBe(third);
        statement.PaidAt.ShouldBe(Now.AddMinutes(3));
    }
}

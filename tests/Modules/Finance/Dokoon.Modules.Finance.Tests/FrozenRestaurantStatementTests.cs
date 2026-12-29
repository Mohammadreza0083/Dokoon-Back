using Dokoon.Modules.Finance.Domain;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Finance.Tests;

public sealed class FrozenRestaurantStatementTests
{
    private static readonly DateTimeOffset FrozenAt = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Online_debt_payment_is_recorded_and_reduces_carry()
    {
        var statement = FrozenRestaurantStatement.Freeze(Ids.New(), Ids.New(), "Restaurant", Ids.New(), FrozenAt,
            "Period approved", [new FrozenOrder(Ids.New(), 100_000, 12_000, 0, 100_000, 0, 100_000)], 8_000, 15_000);
        statement.DebtPayments.ShouldBe(15_000);
        statement.Net.ShouldBe(-5_000);
    }

    [Fact]
    public void Payout_records_the_same_id_and_amount_once()
    {
        var actor = Ids.New();
        var statement = FrozenRestaurantStatement.Freeze(Ids.New(), Ids.New(), "Restaurant", actor, FrozenAt,
            "Period approved", [new FrozenOrder(Ids.New(), 550_000, 66_000, 550_000, 0, 50_000, 0)], 4_000);
        var id = statement.Id;
        var recorded = FrozenAt.AddHours(1);

        statement.ConfirmPaid(actor, "Confirmed bank transfer", recorded).IsSuccess.ShouldBeTrue();
        statement.ConfirmPaid(Ids.New(), "A repeat request", recorded.AddHours(1)).Error.Code.ShouldBe("ALREADY_RECORDED");

        statement.Id.ShouldBe(id);
        statement.Net.ShouldBe(430_000);
        statement.PaidAt.ShouldBe(recorded);
        statement.PaidBy.ShouldBe(actor);
    }

    [Fact]
    public void A_debt_statement_cannot_be_marked_paid()
    {
        var actor = Ids.New();
        var statement = FrozenRestaurantStatement.Freeze(Ids.New(), Ids.New(), "Restaurant", actor, FrozenAt,
            "Period approved", [new FrozenOrder(Ids.New(), 100_000, 12_000, 0, 100_000, 0, 100_000)], 0);

        statement.ConfirmPaid(actor, "Confirmed bank transfer", FrozenAt).Error.Code.ShouldBe("NOT_PAYABLE");
        statement.PaidAt.ShouldBeNull();
    }

    [Theory]
    [InlineData(49_999_999, true)]
    [InlineData(50_000_000, false)]
    public void Payout_threshold_is_inclusive(long amount, bool paid)
    {
        var actor = Ids.New();
        var statement = FrozenRestaurantStatement.Freeze(Ids.New(), Ids.New(), "Restaurant", actor, FrozenAt,
            "Period approved", [new FrozenOrder(Ids.New(), amount, 0, amount, 0, 0, 0)], 0);

        statement.ConfirmPaid(actor, "Confirmed bank transfer", FrozenAt).IsSuccess.ShouldBeTrue();
        (statement.PaidAt is not null).ShouldBe(paid);
    }

    [Fact]
    public void Second_approval_requires_a_distinct_and_eligible_actor_and_preserves_both_reasons()
    {
        var first = Ids.New();
        var second = Ids.New();
        var statement = FrozenRestaurantStatement.Freeze(Ids.New(), Ids.New(), "Restaurant", first, FrozenAt,
            "Period approved", [new FrozenOrder(Ids.New(), 50_000_000, 0, 50_000_000, 0, 0, 0)], 0);

        statement.ConfirmPaid(first, "First approval", FrozenAt).IsSuccess.ShouldBeTrue();
        statement.FirstApprovedBy.ShouldBe(first);
        statement.FirstApprovedAt.ShouldBe(FrozenAt);
        statement.ConfirmPaid(first, "Same actor", FrozenAt.AddMinutes(1), validFirstApprover: first)
            .Error.Code.ShouldBe("SECOND_APPROVER_REQUIRED");
        statement.PaidAt.ShouldBeNull();

        // Raising the configured threshold must not bypass the existing first approval.
        statement.ConfirmPaid(second, "Second approval", FrozenAt.AddMinutes(2), 60_000_000, first)
            .IsSuccess.ShouldBeTrue();
        statement.PaidBy.ShouldBe(second);
        statement.FirstApprovedBy.ShouldBe(first);
        statement.FirstApprovalReason.ShouldBe("First approval");
        statement.PayoutReason.ShouldBe("Second approval");
        statement.PaidAt.ShouldBe(FrozenAt.AddMinutes(2));
    }
    [Fact]
    public void Frozen_rescue_difference_is_deducted_once()
    {
        var statement = FrozenRestaurantStatement.Freeze(Ids.New(), Ids.New(), "Restaurant", Ids.New(), FrozenAt,
            "Period approved", [new FrozenOrder(Ids.New(), 550000, 60000, 550000, 0, 50000, 0, 12m, 0, 20000)], 4000);
        statement.CourierRescueDiff.ShouldBe(20000);
        statement.Net.ShouldBe(416000);
    }

    [Fact]
    public void Debt_payment_and_rescue_difference_both_reach_the_net_once()
    {
        var statement = FrozenRestaurantStatement.Freeze(Ids.New(), Ids.New(), "Restaurant", Ids.New(), FrozenAt,
            "Period approved", [new FrozenOrder(Ids.New(), 550000, 60000, 550000, 0, 50000, 0, 12m, 0, 20000)], 4000, 1000);
        statement.DebtPayments.ShouldBe(1000);
        statement.CourierRescueDiff.ShouldBe(20000);
        statement.Net.ShouldBe(417000);
    }
}

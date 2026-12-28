using Dokoon.Modules.Dispatch.Domain.Finance;

namespace Dokoon.Modules.Dispatch.Tests;

public sealed class CourierStatementTests
{
    private static readonly DateOnly Start = new(2026, 12, 12);
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Freeze_captures_cash_and_earnings_and_confirmation_is_idempotent()
    {
        var city = Ids.New();
        var fleet = Ids.New();
        var actor = Ids.New();
        var statement = CourierSettlement.Freeze(fleet, true, city, Start, actor, Now, "Period closed",
            [new(Ids.New(), 100, 40), new(Ids.New(), 80, 0)]).Value;

        statement.Id.ShouldNotBe(Guid.Empty);
        statement.CityId.ShouldBe(city);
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

        var statement = CourierSettlement.Freeze(Ids.New(), false, Ids.New(), Start, actor, Now, "Period closed",
            [new(Ids.New(), 40, 50)]).Value;
        statement.ConfirmPaid(actor, Now, "Attempted confirmation").Error.Code.ShouldBe("STATEMENT_NOT_PAYABLE");
        statement.PaidAt.ShouldBeNull();
        statement.Amount.ShouldBe(-10L);
    }
}

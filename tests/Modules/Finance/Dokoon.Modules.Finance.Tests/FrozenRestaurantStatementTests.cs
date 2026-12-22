using Dokoon.Modules.Finance.Domain;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Finance.Tests;

public sealed class FrozenRestaurantStatementTests
{
    private static readonly DateTimeOffset FrozenAt = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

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
}

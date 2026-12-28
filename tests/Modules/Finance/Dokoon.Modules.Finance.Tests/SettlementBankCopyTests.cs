using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Finance.Application;
using Dokoon.Modules.Finance.Domain;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Finance.Tests;

public sealed class SettlementBankCopyTests
{
    [Theory]
    [InlineData("HOLDER")]
    [InlineData("SHEBA")]
    public async Task Copying_bank_details_uses_an_explicit_unverified_snapshot_error(string field)
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = Ids.New();
        var city = Ids.New();
        var scopes = Substitute.For<IAdminCityScope>();
        scopes.GetAsync(actor, ct).Returns(new AdminCityScope(city));
        var now = new DateTimeOffset(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
        var statement = FrozenRestaurantStatement.Freeze(Ids.New(), city, "Restaurant", actor, now,
            "Settlement approved", [new FrozenOrder(Ids.New(), 100_000, 12_000, 100_000, 0, 0, 0)], 0);
        var statements = Substitute.For<IFrozenStatementStore>();
        statements.FindAsync(statement.Id, city, ct).Returns(statement);
        var audit = Substitute.For<IAdminAuditLog>();
        var handler = new CopySettlementFieldHandler(scopes, statements, audit);

        var result = await handler.Handle(new CopySettlementFieldCommand(actor, statement.Id, field), ct);

        result.Error.Code.ShouldBe("PAYOUT_ACCOUNT_UNAVAILABLE");
        result.Error.Details.ShouldNotBeNull();
        result.Error.Details["reason"].ShouldBe("NO_VERIFIED_BANK_SNAPSHOT");
        audit.ReceivedCalls().ShouldBeEmpty();
    }
}

using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Finance.Application;
using Dokoon.Modules.Finance.Domain;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Finance.Tests;

public sealed class CourierStatementAdminTests
{
    private static readonly Guid Account = Ids.New();

    private static IPayoutAccounts Accounts(bool verified = true)
    {
        var accounts = Substitute.For<IPayoutAccounts>();
        accounts.CurrentAsync(Arg.Any<PayoutBeneficiary>(), Arg.Any<CancellationToken>()).Returns(verified ? Account : null);
        accounts.SummariesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(
            new Dictionary<Guid, PayoutAccountSummary> { [Account] = new("Checked holder", "Test bank", "IR62 **** 4567") });
        return accounts;
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Week = new(2026, 12, 12);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Freeze_resolves_the_correct_beneficiary_without_reassigning_fleet_deliveries(bool fleet)
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = Ids.New();
        var city = Ids.New();
        var directoryId = Ids.New();
        var beneficiary = fleet ? directoryId : Ids.New();
        var scope = Substitute.For<IAdminCityScope>();
        scope.GetAsync(actor, ct).Returns(new AdminCityScope(city));
        var confirmation = Substitute.For<IAdminRiskConfirmation>();
        confirmation.VerifyAsync(actor, "fixture confirmation", ct).Returns(Result.Success());
        var names = Substitute.For<ICourierStatementBeneficiaries>();
        if (!fleet)
        {
            names.CourierUserIdAsync(directoryId, ct).Returns(beneficiary);
        }

        var ledger = Substitute.For<ICourierStatementLedger>();
        var request = new CourierStatementFreeze(beneficiary, fleet, city, Week, actor, Now, "Freeze approved week", Account);
        var frozen = new CourierStatementSnapshot(Ids.New(), beneficiary, fleet, city, Week, Week.AddDays(6),
            95_000, 15_000, 80_000, 4, Now, null, PayoutAccountId: Account);
        ledger.FreezeAsync(request, ct).Returns(Result<CourierStatementSnapshot>.Success(frozen));
        names.DisplayNamesAsync(Arg.Any<IReadOnlyList<CourierStatementBeneficiary>>(), ct).Returns(
            new Dictionary<CourierStatementBeneficiary, string> { [new(beneficiary, fleet)] = "Partner display name" });
        var handler = new FreezeCourierStatementHandler(scope, confirmation, names, ledger, new FakeTimeProvider(Now), new PayoutApprovalPolicy(PayoutApproval.DefaultThreshold), Accounts());

        var result = await handler.Handle(new FreezeCourierStatementCommand(actor, directoryId, fleet, city, Week,
            "Freeze approved week", "fixture confirmation"), ct);

        await ledger.Received(1).FreezeAsync(request, ct);
        result.Value.Id.ShouldBe(frozen.Id);
        result.Value.BeneficiaryId.ShouldBe(beneficiary);
        result.Value.IsFleet.ShouldBe(fleet);
        result.Value.Net.ShouldBe(80_000);
        result.Value.HolderName.ShouldBe("Checked holder");
        result.Value.ShebaMasked.ShouldBe("IR62 **** 4567");
        result.Value.BankCopyBlockedReason.ShouldBeNull();
    }

    [Fact]
    public async Task Confirmation_passes_the_exact_statement_id_and_assigned_city_to_the_ledger()
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = Ids.New();
        var city = Ids.New();
        var id = Ids.New();
        var beneficiary = Ids.New();
        var scope = Substitute.For<IAdminCityScope>();
        scope.GetAsync(actor, ct).Returns(new AdminCityScope(city));
        var confirmation = Substitute.For<IAdminRiskConfirmation>();
        confirmation.VerifyAsync(actor, "fixture confirmation", ct).Returns(Result.Success());
        var ledger = Substitute.For<ICourierStatementLedger>();
        var frozen = new CourierStatementSnapshot(id, beneficiary, true, city, Week, Week.AddDays(6), 95_000, 15_000,
            80_000, 4, Now.AddHours(-2), Now);
        ledger.FindAsync(id, city, ct).Returns(frozen with { PaidAt = null });
        ledger.ConfirmPaidAsync(id, city, actor, Now, "Bank transfer recorded", ct, payoutAccountId: Account)
            .Returns(Result<CourierStatementSnapshot>.Success(frozen));
        var names = Substitute.For<ICourierStatementBeneficiaries>();
        names.DisplayNamesAsync(Arg.Any<IReadOnlyList<CourierStatementBeneficiary>>(), ct).Returns(
            new Dictionary<CourierStatementBeneficiary, string>());
        var handler = new FrozenStatementHandler(scope, confirmation, Substitute.For<IFrozenStatementStore>(),
            Substitute.For<IRestaurantFinanceOrders>(), new FakeTimeProvider(Now), ledger, names, new PayoutApprovalPolicy(PayoutApproval.DefaultThreshold), Substitute.For<IAdminAuditLog>(), Accounts());

        var result = await handler.Handle(new ConfirmFrozenStatementPaidCommand(actor, id,
            "Bank transfer recorded", "fixture confirmation"), ct);

        await ledger.Received(1).ConfirmPaidAsync(id, city, actor, Now, "Bank transfer recorded", ct, payoutAccountId: Account);
        result.Value.Id.ShouldBe(id);
        result.Value.Status.ShouldBe("PAID");
        result.Value.Net.ShouldBe(frozen.Amount);
    }

    [Fact]
    public async Task A_courier_statement_without_a_verified_account_is_not_paid()
    {
        var ct = TestContext.Current.CancellationToken;
        var (actor, city, id) = (Ids.New(), Ids.New(), Ids.New());
        var scope = Substitute.For<IAdminCityScope>();
        scope.GetAsync(actor, ct).Returns(new AdminCityScope(city));
        var confirmation = Substitute.For<IAdminRiskConfirmation>();
        confirmation.VerifyAsync(actor, "fixture confirmation", ct).Returns(Result.Success());
        var ledger = Substitute.For<ICourierStatementLedger>();
        ledger.FindAsync(id, city, ct).Returns(new CourierStatementSnapshot(id, Ids.New(), false, city, Week, Week.AddDays(6),
            95_000, 15_000, 80_000, 4, Now, null));
        var handler = new FrozenStatementHandler(scope, confirmation, Substitute.For<IFrozenStatementStore>(),
            Substitute.For<IRestaurantFinanceOrders>(), new FakeTimeProvider(Now), ledger, Substitute.For<ICourierStatementBeneficiaries>(),
            new PayoutApprovalPolicy(PayoutApproval.DefaultThreshold), Substitute.For<IAdminAuditLog>(), Accounts(verified: false));

        var result = await handler.Handle(new ConfirmFrozenStatementPaidCommand(actor, id,
            "Bank transfer recorded", "fixture confirmation"), ct);

        result.Error.Code.ShouldBe("PAYOUT_ACCOUNT_UNAVAILABLE");
        await ledger.DidNotReceiveWithAnyArgs().ConfirmPaidAsync(default, default, default, default, default!, ct);
    }

    [Fact]
    public async Task Cross_city_freeze_stops_before_reauthentication_or_ledger_access()
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = Ids.New();
        var scope = Substitute.For<IAdminCityScope>();
        scope.GetAsync(actor, ct).Returns(new AdminCityScope(Ids.New()));
        var confirmation = Substitute.For<IAdminRiskConfirmation>();
        var names = Substitute.For<ICourierStatementBeneficiaries>();
        var ledger = Substitute.For<ICourierStatementLedger>();
        var handler = new FreezeCourierStatementHandler(scope, confirmation, names, ledger, new FakeTimeProvider(Now), new PayoutApprovalPolicy(PayoutApproval.DefaultThreshold), Accounts());

        var result = await handler.Handle(new FreezeCourierStatementCommand(actor, Ids.New(), true, Ids.New(), Week,
            "Freeze approved week", "fixture confirmation"), ct);

        result.Error.ShouldBe(CommonErrors.Forbidden);
        confirmation.ReceivedCalls().ShouldBeEmpty();
        ledger.ReceivedCalls().ShouldBeEmpty();
        names.ReceivedCalls().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task An_inactive_out_of_scope_or_reactivated_first_approver_cannot_approve_the_payout(bool outOfScope, bool reactivated)
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = Ids.New();
        var first = Ids.New();
        var city = Ids.New();
        var scope = Substitute.For<IAdminCityScope>();
        scope.GetAsync(actor, ct).Returns(new AdminCityScope(city));
        scope.GetAsync(first, ct).Returns(reactivated ? new AdminCityScope(city) : outOfScope ? new AdminCityScope(Ids.New()) : null);
        var confirmation = Substitute.For<IAdminRiskConfirmation>();
        confirmation.VerifyAsync(actor, Arg.Any<string>(), ct).Returns(Result.Success());
        var statement = FrozenRestaurantStatement.Freeze(Ids.New(), city, "Restaurant", first, Now.AddHours(-1),
            "Period approved", [new FrozenOrder(Ids.New(), 50_000_000, 0, 50_000_000, 0, 0, 0)], 0);
        statement.ConfirmPaid(first, "First approval", Now.AddMinutes(-15)).IsSuccess.ShouldBeTrue();
        var store = Substitute.For<IFrozenStatementStore>();
        store.FindAsync(statement.Id, city, ct).Returns(statement);
        var audit = Substitute.For<IAdminAuditLog>();
        audit.HasAdminStatusChangedSinceAsync(first, Now.AddMinutes(-15), ct).Returns(reactivated);
        var handler = new FrozenStatementHandler(scope, confirmation, store, Substitute.For<IRestaurantFinanceOrders>(),
            new FakeTimeProvider(Now), Substitute.For<ICourierStatementLedger>(),
            Substitute.For<ICourierStatementBeneficiaries>(), new PayoutApprovalPolicy(PayoutApproval.DefaultThreshold), audit, Accounts());

        var result = await handler.Handle(new ConfirmFrozenStatementPaidCommand(actor, statement.Id,
            "Confirm payout", "fixture confirmation"), ct);

        result.Value.Status.ShouldBe("PENDING");
        result.Value.FirstApprovedBy.ShouldBe(actor);
        result.Value.RequiresSecondApproval.ShouldBeTrue();
        await audit.Received(1).WriteAsync(actor, "settlement.payout.requested", statement.Id.ToString("D"), ct);
        await audit.DidNotReceive().WriteAsync(actor, "settlement.payout.confirmed", statement.Id.ToString("D"), ct);
    }

    [Fact]
    public async Task A_restaurant_statement_takes_only_orders_of_closed_periods()
    {
        var ct = TestContext.Current.CancellationToken;
        var (actor, city, restaurant) = (Ids.New(), Ids.New(), Ids.New());
        var scope = Substitute.For<IAdminCityScope>();
        scope.GetAsync(actor, ct).Returns(new AdminCityScope(city));
        var confirmation = Substitute.For<IAdminRiskConfirmation>();
        confirmation.VerifyAsync(actor, "fixture confirmation", ct).Returns(Result.Success());
        var store = Substitute.For<IFrozenStatementStore>();
        store.FinalizedOrdersAsync(restaurant, ct).Returns(new HashSet<Guid>());
        store.PendingDebtPaymentsAsync(restaurant, city, ct).Returns(Array.Empty<DebtPayment>());
        var orders = Substitute.For<IRestaurantFinanceOrders>();
        orders.StreamAsync(default, default, default, default, ct).ReturnsForAnyArgs(AsyncEnumerable.Empty<FinanceOrder>());
        var handler = new FrozenStatementHandler(scope, confirmation, store, orders, new FakeTimeProvider(Now),
            Substitute.For<ICourierStatementLedger>(), Substitute.For<ICourierStatementBeneficiaries>(),
            new PayoutApprovalPolicy(PayoutApproval.DefaultThreshold), Substitute.For<IAdminAuditLog>(), Accounts());

        var result = await handler.Handle(new FreezeRestaurantStatementCommand(actor, restaurant, city,
            "Freeze approved period", "fixture confirmation"), ct);

        result.Error.Code.ShouldBe("NO_ELIGIBLE_ORDERS");
        // Now is day 2 of the Persian month Dey, so the last period closed at the midnight that ended Azar.
        _ = orders.Received(1).StreamAsync(restaurant, null, new DateTimeOffset(2026, 12, 21, 20, 30, 0, TimeSpan.Zero), false, ct);
    }
}

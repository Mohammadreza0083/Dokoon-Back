using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Finance.Application;
using Dokoon.Modules.Finance.Domain;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Finance.Tests;

public sealed class AdminFinanceExportTests
{
    private const string Ip = "192.0.2.10";
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private readonly Guid _actor = Ids.New();
    private readonly Guid _city = Ids.New();
    private readonly IAdminCityScope _scopes = Substitute.For<IAdminCityScope>();
    private readonly ICommissionOrderReads _orders = Substitute.For<ICommissionOrderReads>();
    private readonly IFrozenStatementStore _statements = Substitute.For<IFrozenStatementStore>();
    private readonly ICourierStatementLedger _ledger = Substitute.For<ICourierStatementLedger>();
    private readonly ICourierStatementBeneficiaries _names = Substitute.For<ICourierStatementBeneficiaries>();
    private readonly IAdminAuditLog _audit = Substitute.For<IAdminAuditLog>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private AdminFinanceExportHandler Handler => new(_scopes, _orders, _statements, _ledger, _names, _audit, Substitute.For<IPayoutAccounts>());

    [Fact]
    public async Task Restaurant_export_uses_the_assigned_city_reports_truncation_and_quotes_formulas()
    {
        _scopes.GetAsync(_actor, Ct).Returns(new AdminCityScope(_city));
        var statement = FrozenRestaurantStatement.Freeze(Ids.New(), _city, "=HYPERLINK(1)", _actor, Now,
            "Settlement approved", [new FrozenOrder(Ids.New(), 100_000, 12_000, 100_000, 0, 0, 0)], 0);
        _statements.ListAsync(_city, "PENDING", "cafe", 0, 1_000, Ct)
            .Returns((1_001, (IReadOnlyList<FrozenRestaurantStatement>)[statement]));

        var result = await Handler.Handle(new ExportSettlementsQuery(_actor, Ids.New(), true, "PENDING", " cafe ", Ip), Ct);

        result.Value.Truncated.ShouldBeTrue();
        var row = result.Value.Rows.ShouldHaveSingleItem();
        row.Length.ShouldBe(result.Value.Columns.Count);
        row[0].ShouldBe("'=HYPERLINK(1)");
        row[2].ShouldBe(12_000L);
        row[7].ShouldBeNull();
        row[8].ShouldBe(0L);
        result.Value.Columns[8].Key.ShouldBe("courierCommission");
        await _audit.Received(1).WriteExportServedAsync(_actor, "settlements-restaurant", _city, 1, Ip, Ct);
    }

    [Fact]
    public async Task Courier_export_uses_the_requested_city_of_a_global_admin()
    {
        _scopes.GetAsync(_actor, Ct).Returns(new AdminCityScope(null));
        var courier = Ids.New();
        var week = new DateOnly(2026, 12, 12);
        _ledger.ListAsync(_city, "paid", null, 1, 1_000, Ct).Returns(new CourierStatementPage(1,
            [new CourierStatementSnapshot(Ids.New(), courier, false, _city, week, week.AddDays(6), 95_000, 15_000, 80_000, 4, Now, Now)]));
        _names.DisplayNamesAsync(Arg.Any<IReadOnlyList<CourierStatementBeneficiary>>(), Ct).Returns(
            new Dictionary<CourierStatementBeneficiary, string> { [new(courier, false)] = "Courier name" });

        var result = await Handler.Handle(new ExportSettlementsQuery(_actor, _city, false, "PAID", null, Ip), Ct);

        result.Value.Truncated.ShouldBeFalse();
        result.Value.Rows.ShouldHaveSingleItem().ShouldBe(["Courier name", "PAID", 95_000L, 15_000L, 80_000L, "", "", null]);
        await _audit.Received(1).WriteExportServedAsync(_actor, "settlements-courier", _city, 1, Ip, Ct);
    }

    [Fact]
    public async Task Commission_export_ignores_a_foreign_city_for_a_city_admin()
    {
        _scopes.GetAsync(_actor, Ct).Returns(new AdminCityScope(_city));
        var restaurant = Ids.New();
        _orders.SummarizeAsync(Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Ct).Returns([]);
        var day = new DateOnly(2026, 12, 20);

        var result = await Handler.Handle(new ExportCommissionQuery(
            new GetCommissionReportQuery(_actor, Ids.New(), restaurant, day, day), Ip), Ct);

        result.Value.Rows.ShouldBeEmpty();
        await _orders.Received(1).SummarizeAsync(_city, restaurant, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Ct);
        await _audit.Received(1).WriteExportServedAsync(_actor, "commission", _city, 0, Ip, Ct);
    }

    [Fact]
    public async Task An_admin_without_a_scope_gets_no_rows_and_no_served_entry()
    {
        var day = new DateOnly(2026, 12, 20);

        var settlements = await Handler.Handle(new ExportSettlementsQuery(_actor, _city, true, null, null, Ip), Ct);
        var commission = await Handler.Handle(new ExportCommissionQuery(
            new GetCommissionReportQuery(_actor, _city, null, day, day), Ip), Ct);

        settlements.Error.ShouldBe(CommonErrors.Forbidden);
        commission.Error.ShouldBe(CommonErrors.Forbidden);
        _audit.ReceivedCalls().ShouldBeEmpty();
        _statements.ReceivedCalls().ShouldBeEmpty();
        _orders.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failed_audit_write_prevents_delivery()
    {
        _scopes.GetAsync(_actor, Ct).Returns(new AdminCityScope(null));
        _statements.ListAsync(null, null, null, 0, 1_000, Ct).Returns((0, (IReadOnlyList<FrozenRestaurantStatement>)[]));
        _audit.WriteExportServedAsync(_actor, Arg.Any<string>(), null, 0, Ip, Ct)
            .Returns(Task.FromException(new InvalidOperationException("audit store is down")));

        await Should.ThrowAsync<InvalidOperationException>(async () =>
            await Handler.Handle(new ExportSettlementsQuery(_actor, null, true, null, null, Ip), Ct));
    }

    [Theory]
    [InlineData("UNKNOWN", 1)]
    [InlineData("PAID", 81)]
    public void Settlement_export_has_the_same_filter_limits_as_the_list(string status, int searchLength)
        => new ExportSettlementsValidator().Validate(new ExportSettlementsQuery(_actor, null, true, status,
            new string('a', searchLength), Ip)).IsValid.ShouldBeFalse();
}

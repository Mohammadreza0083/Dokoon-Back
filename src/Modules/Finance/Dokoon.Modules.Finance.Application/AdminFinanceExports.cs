using Dokoon.BuildingBlocks.Application.Exports;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Finance.Application;

public sealed record FinanceExportColumn(string Key, string Label, string Kind);
public sealed record FinanceExportTable(string Title, IReadOnlyList<FinanceExportColumn> Columns,
    IReadOnlyList<object?[]> Rows, bool Truncated);

public sealed record ExportCommissionQuery(GetCommissionReportQuery Report, string? RemoteIp)
    : IQuery<Result<FinanceExportTable>>, IAdminRequest
{
    public Guid ActorUserId => Report.ActorUserId;
    public string Permission => FinanceAdminPolicy.Manage;
}

public sealed record ExportSettlementsQuery(Guid ActorUserId, Guid? CityId, bool Restaurant, string? Status,
    string? Search, string? RemoteIp) : IQuery<Result<FinanceExportTable>>, IAdminRequest
{
    public string Permission => FinanceAdminPolicy.Manage;
}

public sealed class ExportCommissionValidator : AbstractValidator<ExportCommissionQuery>
{
    public ExportCommissionValidator()
        => RuleFor(query => query.Report).NotNull().SetValidator(new GetCommissionReportQueryValidator());
}

public sealed class ExportSettlementsValidator : AbstractValidator<ExportSettlementsQuery>
{
    public ExportSettlementsValidator()
        => RuleFor(query => new ListFrozenStatementsQuery(query.ActorUserId, query.CityId,
            query.Restaurant ? "RESTAURANT" : "COURIER", query.Status, query.Search, 1, 100))
            .SetValidator(new ListFrozenStatementsValidator());
}

public sealed class AdminFinanceExportHandler(IAdminCityScope scopes, ICommissionOrderReads orders, IFrozenStatementStore store,
    ICourierStatementLedger courierStatements, ICourierStatementBeneficiaries beneficiaries, IAdminAuditLog audit,
    IPayoutAccounts accounts)
    : IQueryHandler<ExportCommissionQuery, Result<FinanceExportTable>>,
      IQueryHandler<ExportSettlementsQuery, Result<FinanceExportTable>>
{
    private const int MaximumSettlementRows = 1_000;

    private static readonly FinanceExportColumn[] CommissionColumns =
    [
        new("method", "\u0631\u0648\u0634 \u062A\u062D\u0648\u06CC\u0644", "text"),
        new("orders", "\u0633\u0641\u0627\u0631\u0634", "number"),
        new("grossTotal", "\u062C\u0645\u0639 \u06A9\u0644 (\u062A\u0648\u0645\u0627\u0646)", "money"),
        new("commission", "\u06A9\u0645\u06CC\u0633\u06CC\u0648\u0646 (\u062A\u0648\u0645\u0627\u0646)", "money"),
        new("courierCommission", "\u06A9\u0645\u06CC\u0633\u06CC\u0648\u0646 \u067E\u06CC\u06A9", "money"),
    ];

    private static readonly FinanceExportColumn[] RestaurantColumns =
    [
        new("name", "\u0631\u0633\u062A\u0648\u0631\u0627\u0646", "text"),
        new("status", "\u0648\u0636\u0639\u06CC\u062A", "text"),
        new("commission", "\u06A9\u0645\u06CC\u0633\u06CC\u0648\u0646", "money"),
        new("cashHeld", "\u0646\u0642\u062F \u0646\u0632\u062F \u0631\u0633\u062A\u0648\u0631\u0627\u0646", "money"),
        new("net", "\u062E\u0627\u0644\u0635", "money"),
        new("holderName", "\u0635\u0627\u062D\u0628 \u062D\u0633\u0627\u0628", "text"),
        new("bank", "\u0628\u0627\u0646\u06A9", "text"),
        new("shebaMasked", "\u0634\u0628\u0627 (\u067E\u0648\u0634\u0627\u0646\u062F\u0647)", "text"),
        new("courierCommission", "\u06A9\u0645\u06CC\u0633\u06CC\u0648\u0646 \u067E\u06CC\u06A9", "money"),
        new("debtPayments", "\u067E\u0631\u062F\u0627\u062E\u062A \u0622\u0646\u0644\u0627\u06CC\u0646 \u0628\u062F\u0647\u06CC", "money"),
        new("courierRescueDiff", FinanceLabels.CourierRescueDiff, "money"),
    ];

    private static readonly FinanceExportColumn[] CourierColumns =
    [
        new("name", "\u067E\u06CC\u06A9", "text"),
        new("status", "\u0648\u0636\u0639\u06CC\u062A", "text"),
        new("earned", "\u062F\u0631\u0622\u0645\u062F", "money"),
        new("cashInHand", "\u0646\u0642\u062F \u0646\u0632\u062F \u067E\u06CC\u06A9", "money"),
        new("net", "\u062E\u0627\u0644\u0635", "money"),
        new("holderName", "\u0635\u0627\u062D\u0628 \u062D\u0633\u0627\u0628", "text"),
        new("bank", "\u0628\u0627\u0646\u06A9", "text"),
        new("shebaMasked", "\u0634\u0628\u0627 (\u067E\u0648\u0634\u0627\u0646\u062F\u0647)", "text"),
    ];

    public async ValueTask<Result<FinanceExportTable>> Handle(ExportCommissionQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var scope = await scopes.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var cityId = scope.CityId ?? query.Report.CityId;
        var report = await CommissionReportReader.ReadAsync(orders, query.Report, cityId, cancellationToken);
        var rows = report.Rows.Select(row => SpreadsheetCells.Row(
            CommissionMethod(row), row.Orders, row.GrossTotal, row.Commission, row.CourierCommission)).ToArray();
        await audit.WriteExportServedAsync(query.ActorUserId, "commission", cityId, rows.Length, query.RemoteIp, cancellationToken);
        return new FinanceExportTable("\u06AF\u0632\u0627\u0631\u0634 \u06A9\u0645\u06CC\u0633\u06CC\u0648\u0646", CommissionColumns, rows, false);
    }

    public async ValueTask<Result<FinanceExportTable>> Handle(ExportSettlementsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var scope = await scopes.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var cityId = scope.CityId ?? query.CityId;
        var search = query.Search?.Trim();
        var (total, statements) = query.Restaurant
            ? await RestaurantStatementsAsync(cityId, query.Status, search, cancellationToken)
            : await CourierStatementsAsync(cityId, query.Status, search, cancellationToken);
        var described = await accounts.DescribeAsync(statements, cancellationToken);
        var rows = described.Select(row => query.Restaurant
            ? SpreadsheetCells.Row(row.Name, row.Status, row.Commission, row.CashHeld, row.Net, row.HolderName, row.Bank, row.ShebaMasked, row.CourierCommission, row.DebtPayments, row.CourierRescueDiff)
            : SpreadsheetCells.Row(row.Name, row.Status, row.Earned, row.CashInHand, row.Net, row.HolderName, row.Bank, row.ShebaMasked)).ToArray();

        var list = query.Restaurant ? "settlements-restaurant" : "settlements-courier";
        await audit.WriteExportServedAsync(query.ActorUserId, list, cityId, rows.Length, query.RemoteIp, cancellationToken);
        return query.Restaurant
            ? new FinanceExportTable("\u062A\u0633\u0648\u06CC\u0647\u200C\u06CC \u0631\u0633\u062A\u0648\u0631\u0627\u0646\u200C\u0647\u0627", RestaurantColumns, rows, total > rows.Length)
            : new FinanceExportTable("\u062A\u0633\u0648\u06CC\u0647\u200C\u06CC \u067E\u06CC\u06A9\u200C\u0647\u0627", CourierColumns, rows, total > rows.Length);
    }

    private async Task<(int Total, FrozenStatementDto[] Items)> RestaurantStatementsAsync(Guid? cityId, string? status,
        string? search, CancellationToken ct)
    {
        var (total, items) = await store.ListAsync(cityId, status, search, 0, MaximumSettlementRows, ct);
        return (total, items.Select(FrozenStatementHandler.ToDto).ToArray());
    }

    private async Task<(int Total, FrozenStatementDto[] Items)> CourierStatementsAsync(Guid? cityId, string? status,
        string? search, CancellationToken ct)
    {
        var page = await courierStatements.ListAsync(cityId, status?.ToLowerInvariant(), search, 1, MaximumSettlementRows, ct);
        var ids = page.Items.Select(CourierStatementPresentation.Beneficiary).Distinct().ToArray();
        var names = await beneficiaries.DisplayNamesAsync(ids, ct);
        return (page.Total, page.Items.Select(row => CourierStatementPresentation.Map(row, names)).ToArray());
    }

    private static string CommissionMethod(CommissionRowDto row) => (row.FulfillmentType, row.DeliveryProvider) switch
    {
        ("PICKUP", _) => "\u062D\u0636\u0648\u0631\u06CC",
        ("DELIVERY", "RESTAURANT") => "\u067E\u06CC\u06A9 \u0631\u0633\u062A\u0648\u0631\u0627\u0646",
        ("DELIVERY", "LOGHMECHI") => "\u067E\u06CC\u06A9 \u0644\u0642\u0645\u0647\u200C\u0686\u06CC",
        _ => "\u0627\u0631\u0633\u0627\u0644",
    };
}

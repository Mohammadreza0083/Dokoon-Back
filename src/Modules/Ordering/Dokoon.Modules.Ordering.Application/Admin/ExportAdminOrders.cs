using Dokoon.BuildingBlocks.Application.Exports;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.Admin;

public sealed record AdminOrderExportColumn(string Key, string Label, string Kind);
public sealed record AdminOrderExportTable(string Title, IReadOnlyList<AdminOrderExportColumn> Columns,
    IReadOnlyList<object?[]> Rows, bool Truncated);

public sealed record ExportAdminOrders(Guid ActorUserId, AdminOrderFilter Filter) : IQuery<Result<AdminOrderExportTable>>, IAdminRequest
{
    public string Permission => AdminOrderPermissions.Read;
}

public sealed class ExportAdminOrdersValidator : AbstractValidator<ExportAdminOrders>
{
    public ExportAdminOrdersValidator()
        => RuleFor(request => new ListAdminOrders(request.ActorUserId, request.Filter)).SetValidator(new ListAdminOrdersValidator());
}

public sealed class ExportAdminOrdersHandler(IAdminCityScope scopes, IAdminOrderStore store, IAdminAuditLog audit)
    : IQueryHandler<ExportAdminOrders, Result<AdminOrderExportTable>>
{
    private const int MaxExportRows = 5_000;

    private static readonly AdminOrderExportColumn[] Columns =
    [
        new("number", "Order number", "text"),
        new("createdAt", "Created", "datetime"),
        new("restaurant", "Restaurant", "text"),
        new("customerPhone", "Customer phone", "phone"),
        new("status", "Status", "text"),
        new("fulfillmentType", "Fulfillment", "text"),
        new("deliveryProvider", "Delivery provider", "text"),
        new("payMethod", "Payment method", "text"),
        new("total", "Customer total", "money"),
    ];

    public async ValueTask<Result<AdminOrderExportTable>> Handle(ExportAdminOrders request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var page = await store.ListAsync(scope.CityId ?? request.Filter.CityId,
            request.Filter with { Page = 1, PageSize = MaxExportRows }, cancellationToken);
        var rows = page.Items.Select(row => SpreadsheetCells.Row(
            row.Number, row.CreatedAt, row.Restaurant.Name, row.CustomerPhone, row.Status,
            row.FulfillmentType, row.DeliveryProvider, row.PayMethod, row.Total)).ToArray();
        await audit.WriteAsync(request.ActorUserId, "orders.export_served", "orders", cancellationToken);
        return new AdminOrderExportTable("Orders", Columns, rows, page.Total > MaxExportRows);
    }
}

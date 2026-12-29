using System.Runtime.CompilerServices;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Payments.Application.Gateways;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Domain.Refunds;
using Dokoon.SharedKernel;
using Dokoon.SharedKernel.Text;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Payments.Application.Payments;

public sealed record AdminPaymentFilter(Guid ActorUserId, Guid? CityId, string? View, string? Mismatch, string? Search,
    int Page, int PageSize) : IQuery<Result<AdminPaymentPage>>, IAdminRequest
{
    public string Permission => GatewayAdminPolicy.Manage;
}

public sealed record AdminPaymentDetailQuery(Guid ActorUserId, Guid Id) : IQuery<Result<AdminPaymentRow>>, IAdminRequest
{
    public string Permission => GatewayAdminPolicy.Manage;
}

public sealed class AdminPaymentFilterValidator : AbstractValidator<AdminPaymentFilter>
{
    public AdminPaymentFilterValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.Page).InclusiveBetween(1, int.MaxValue / 100);
        RuleFor(query => query.PageSize).InclusiveBetween(1, 100);
        RuleFor(query => query.Search).MaximumLength(80);
        RuleFor(query => query.View).Must(value => value is null or "NEEDS_ACTION" or "REFUNDS" or "SUCCESS" or "FAILED" or "CASH");
        RuleFor(query => query.Mismatch).Must(value => value is null or "ANY" or "CHARGED_WITHOUT_ORDER"
            or "VERIFIED_WITHOUT_SETTLEMENT" or "DUPLICATE");
    }
}

public sealed class AdminPaymentDetailValidator : AbstractValidator<AdminPaymentDetailQuery>
{
    public AdminPaymentDetailValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.Id).NotEmpty();
    }
}

public sealed record AdminPaymentPage(int Page, int PageSize, int Total, IReadOnlyList<AdminPaymentRow> Items);
public sealed record AdminPaymentMismatch(string Type, string Status);
public sealed record AdminPaymentTrail(DateTimeOffset At, string Text);
public sealed record AdminPaymentRefund(Guid Id, long Amount, string State, DateTimeOffset CreatedAt, string? Payer);
public sealed record AdminPaymentRow(Guid Id, Guid? OrderId, string? OrderNumber, string State, AdminPaymentMismatch? Mismatch,
    string? Bank, string? CardMasked, long Amount, long RefundedAmount, long RefundableAmount, string? GatewayName,
    string? GatewayRef, string? GatewayStatusText, DateTimeOffset CreatedAt, IReadOnlyList<string> Actions, bool CanPartialRefund,
    DateTimeOffset? VerifiedAt = null, DateTimeOffset? OrderSentAt = null, IReadOnlyList<AdminPaymentTrail>? Trail = null,
    IReadOnlyList<AdminPaymentRefund>? Refunds = null, string Purpose = "order", Guid? RestaurantId = null);
public sealed record AdminPaymentCandidate(Payment Payment, long Refunded, long Pending);
public sealed record AdminPaymentPosition(DateTimeOffset CreatedAt, Guid Id);

public interface IAdminPaymentReads
{
    Task<IReadOnlyList<AdminPaymentCandidate>> ListAsync(AdminPaymentPosition? before, int take, CancellationToken ct);
    Task<AdminPaymentCandidate?> FindAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<Refund>> RefundsAsync(Guid id, CancellationToken ct);

    /// <summary>Who pays for each admin refund of the payment, by refund id.</summary>
    Task<IReadOnlyDictionary<Guid, string>> PayersAsync(Guid id, CancellationToken ct);
}

public sealed class AdminPaymentReadHandler(IAdminCityScope scopes, IAdminPaymentReads payments, IOrderPaymentView orders,
    IAdminCashPayments cash, AdminPaymentPresenter presenter) : IQueryHandler<AdminPaymentFilter, Result<AdminPaymentPage>>,
    IQueryHandler<AdminPaymentDetailQuery, Result<AdminPaymentRow>>
{
    private const int BatchSize = 128;

    public async ValueTask<Result<AdminPaymentPage>> Handle(AdminPaymentFilter query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var scope = await scopes.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null) return CommonErrors.Forbidden;

        var city = scope.CityId ?? query.CityId;
        var search = query.Search is null ? null : PersianText.NormalizeDigits(query.Search.Trim());
        await using var online = OnlineAsync(query, city, search, cancellationToken).GetAsyncEnumerator(cancellationToken);
        await using var local = CashAsync(query, city, search, cancellationToken).GetAsyncEnumerator(cancellationToken);
        var hasOnline = await online.MoveNextAsync();
        var hasCash = await local.MoveNextAsync();
        var skip = (query.Page - 1) * query.PageSize;
        var rows = new List<AdminPaymentRow>(query.PageSize);
        var total = 0;
        while (hasOnline || hasCash)
        {
            var takeOnline = hasOnline && (!hasCash || Newer(online.Current, local.Current));
            var row = takeOnline ? online.Current : local.Current;
            if (total >= skip && rows.Count < query.PageSize) rows.Add(row);
            total++;
            if (takeOnline) hasOnline = await online.MoveNextAsync();
            else hasCash = await local.MoveNextAsync();
        }

        return new AdminPaymentPage(query.Page, query.PageSize, total, rows);
    }

    public async ValueTask<Result<AdminPaymentRow>> Handle(AdminPaymentDetailQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var scope = await scopes.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null) return CommonErrors.Forbidden;

        if (await payments.FindAsync(query.Id, cancellationToken) is not { } found)
        {
            return await cash.FindAsync(query.Id, scope.CityId, cancellationToken) is { } cashOrder
                ? AdminPaymentPresenter.Cash(cashOrder) with { Trail = [], Refunds = [] } : CommonErrors.NotFound;
        }

        var order = found.Payment.OrderId is { } id ? (await orders.GetAsync([id], cancellationToken)).SingleOrDefault() : null;
        return scope.Allows(order?.CityId)
            ? await presenter.DetailAsync(found, order, cancellationToken)
            : CommonErrors.NotFound;
    }

    private async IAsyncEnumerable<AdminPaymentRow> OnlineAsync(AdminPaymentFilter query, Guid? city, string? search,
        [EnumeratorCancellation] CancellationToken ct)
    {
        if (query.View == "CASH") yield break;
        AdminPaymentPosition? cursor = null;
        while (true)
        {
            var batch = await payments.ListAsync(cursor, BatchSize, ct);
            if (batch.Count == 0) yield break;
            var context = (await orders.GetAsync(batch.Select(row => row.Payment.OrderId).OfType<Guid>().Distinct().ToArray(), ct))
                .ToDictionary(order => order.OrderId);
            foreach (var item in batch)
            {
                var order = item.Payment.OrderId is { } id ? context.GetValueOrDefault(id) : null;
                if (city is not null && order?.CityId != city) continue;
                var row = presenter.Online(item, order);
                if (!Matches(query, row)) continue;
                if (!string.IsNullOrEmpty(search) && row.OrderNumber?.Contains(search, StringComparison.Ordinal) != true &&
                    row.GatewayRef?.Contains(search, StringComparison.OrdinalIgnoreCase) != true) continue;
                yield return row;
            }

            if (batch.Count < BatchSize) yield break;
            var last = batch[^1].Payment;
            cursor = new(last.CreatedAt, last.Id);
        }
    }

    private async IAsyncEnumerable<AdminPaymentRow> CashAsync(AdminPaymentFilter query, Guid? city, string? search,
        [EnumeratorCancellation] CancellationToken ct)
    {
        if (query.Mismatch is not null || query.View is not (null or "CASH")) yield break;
        CashPaymentCursor? cursor = null;
        while (true)
        {
            var batch = await cash.ListAsync(city, search, cursor, BatchSize, ct);
            foreach (var order in batch) yield return AdminPaymentPresenter.Cash(order);
            if (batch.Count < BatchSize) yield break;
            var last = batch[^1];
            cursor = new(last.PlacedAt, last.Id);
        }
    }

    private static bool Newer(AdminPaymentRow left, AdminPaymentRow right)
        => left.CreatedAt > right.CreatedAt || (left.CreatedAt == right.CreatedAt && left.Id.CompareTo(right.Id) >= 0);

    private static bool Matches(AdminPaymentFilter query, AdminPaymentRow row)
    {
        if (query.Mismatch is { } mismatch && (row.Mismatch is null || (mismatch != "ANY" && row.Mismatch.Type != mismatch)))
            return false;
        return query.View switch
        {
            null => true,
            "NEEDS_ACTION" => row.State is "PENDING" or "CHARGED_UNVERIFIED" || row.Mismatch is { Status: not "RESOLVED" },
            "REFUNDS" => row.State == "REFUND_PENDING" || row.RefundedAmount > 0,
            _ => row.State == query.View,
        };
    }
}

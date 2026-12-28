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
    IReadOnlyList<AdminPaymentRefund>? Refunds = null);
public sealed record AdminPaymentCandidate(Payment Payment, long Refunded, long Pending);
public sealed record AdminPaymentPosition(DateTimeOffset CreatedAt, Guid Id);

public interface IAdminPaymentReads
{
    Task<IReadOnlyList<AdminPaymentCandidate>> ListAsync(AdminPaymentPosition? before, int take, CancellationToken ct);
    Task<AdminPaymentCandidate?> FindAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<Refund>> RefundsAsync(Guid id, CancellationToken ct);
}

public sealed class AdminPaymentReadHandler(IAdminCityScope scopes, IAdminPaymentReads payments, IOrderPaymentView orders,
    IAdminCashPayments cash) : IQueryHandler<AdminPaymentFilter, Result<AdminPaymentPage>>,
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
                ? Cash(cashOrder) with { Trail = [], Refunds = [] } : CommonErrors.NotFound;
        }

        var order = (await orders.GetAsync([found.Payment.OrderId], cancellationToken)).SingleOrDefault();
        if (!scope.Allows(order?.CityId)) return CommonErrors.NotFound;
        var row = Online(found, order);
        var trail = new List<AdminPaymentTrail> { new(found.Payment.CreatedAt, "Payment initiated.") };
        if (found.Payment.SettledAt is { } at && row.GatewayStatusText is { } outcome) trail.Add(new(at, outcome));
        var refunds = await payments.RefundsAsync(query.Id, cancellationToken);
        return row with
        {
            Trail = trail,
            Refunds = refunds.Select(refund => new AdminPaymentRefund(refund.Id, refund.AmountToman,
                refund.Status == RefundStatus.Succeeded ? "DONE" : "PENDING", refund.CreatedAt, null)).ToArray(),
        };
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
            var context = (await orders.GetAsync(batch.Select(row => row.Payment.OrderId).Distinct().ToArray(), ct))
                .ToDictionary(order => order.OrderId);
            foreach (var item in batch)
            {
                var order = context.GetValueOrDefault(item.Payment.OrderId);
                if (city is not null && order?.CityId != city) continue;
                var row = Online(item, order);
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
            foreach (var order in batch) yield return Cash(order);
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

    private static AdminPaymentRow Cash(CashPaymentOrder order)
        => new(order.Id, order.Id, order.Number, "CASH", null, null, null, order.Total, 0, 0, null, null,
            order.PaymentStatus == "cash_collected" ? "Cash collected." : "Cash payment.", order.PlacedAt, [], false);

    private static AdminPaymentRow Online(AdminPaymentCandidate candidate, OrderPaymentView? order)
    {
        var payment = candidate.Payment;
        var verified = payment.Status == PaymentStatus.Succeeded;
        var debited = payment.FailureReason == "amount_mismatch";
        var mismatchType = verified ? order switch
        {
            null => "CHARGED_WITHOUT_ORDER",
            { AppliedPaymentId: null } => "VERIFIED_WITHOUT_SETTLEMENT",
            { AppliedPaymentId: var applied } when applied != payment.Id => "DUPLICATE",
            _ => null,
        } : debited && order is null ? "CHARGED_WITHOUT_ORDER" : null;
        var refundStatus = candidate.Refunded >= payment.AmountToman ? "RESOLVED" : candidate.Pending > 0 ? "CHASING" : "OPEN";
        var mismatch = mismatchType is null ? null : new AdminPaymentMismatch(mismatchType, refundStatus);
        var state = payment.Status switch
        {
            PaymentStatus.Succeeded when candidate.Refunded >= payment.AmountToman => "REFUNDED",
            PaymentStatus.Succeeded when candidate.Pending > 0 => "REFUND_PENDING",
            PaymentStatus.Succeeded => "SUCCESS",
            PaymentStatus.Initiated => "PENDING",
            _ when debited => "CHARGED_UNVERIFIED",
            _ => "FAILED",
        };
        var status = payment.Status switch
        {
            PaymentStatus.Succeeded => "Gateway verified the payment.",
            PaymentStatus.Initiated => "Waiting for the gateway result.",
            PaymentStatus.Expired => "Payment attempt expired.",
            _ when debited => "Gateway reported a different paid amount.",
            _ => "Gateway did not verify the payment.",
        };
        var reference = DisplayReference(payment.RefNumber) ?? DisplayReference(payment.ProviderRef);
        var refundable = verified ? Math.Max(0, payment.AmountToman - candidate.Refunded - candidate.Pending) : 0;
        return new(payment.Id, order?.OrderId, order?.Number, state, mismatch, null, DisplayCard(payment.CardMask),
            payment.AmountToman, candidate.Refunded, refundable, payment.Kind, reference, status, payment.CreatedAt, [], false,
            verified ? payment.SettledAt : null);
    }

    private static string? DisplayCard(string? card)
        => card is { Length: >= 8 and <= 32 } && card[^4..].All(char.IsAsciiDigit) &&
            card.All(character => char.IsAsciiDigit(character) || character is '*' or ' ' or '\u2022' or '-')
            ? $"******{card[^4..]}" : null;

    private static string? DisplayReference(string? value)
        => value is { Length: > 0 and <= 80 } && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
            ? value : null;
}

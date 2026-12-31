using System.Text.Json.Serialization;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Finance.Domain;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Finance.Application;

public sealed record RestaurantSettlementDto(string Id, string Title, string Status, long OnlineSales, long CashSales,
    decimal CommissionPercent, long CommissionAmount, long GrossTotal, long LoghmechiCourierFees,
    long CashReceivedByRestaurant, long Adjustments, long DebtCarriedIn, long DebtCarriedOut, long Net, string NetKind,
    long NetPayable,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ShebaMasked,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? PaidAt, long CourierCommission = 0, long DebtPayments = 0, long CourierRescueDiff = 0)
{
    [JsonIgnore]
    public DateTimeOffset AdjustedAt { get; init; }

    public IReadOnlyList<RestaurantSettlementAdjustment> AdjustmentItems => CourierRescueDiff == 0
        ? [] : [new("COURIER_RESCUE_DIFF", FinanceLabels.CourierRescueDiff, -CourierRescueDiff, "RESTAURANT", AdjustedAt)];
}

public sealed record RestaurantSettlementAdjustment(string Kind, string Label, long Amount, string Payer, DateTimeOffset At);

public sealed record ListRestaurantSettlementsQuery(Guid ManagerId) : IQuery<Result<RestaurantSettlementDto[]>>;
public sealed record GetRestaurantSettlementQuery(Guid ManagerId, string Id) : IQuery<Result<RestaurantSettlementDto>>;
public sealed record GetRestaurantInvoiceQuery(Guid ManagerId, string Id) : IQuery<Result<RestaurantInvoice>>;
public sealed record RestaurantInvoice(byte[] Bytes, string FileName);

public interface IRestaurantInvoiceWriter
{
    byte[] Write(RestaurantSettlementDto settlement);
}

public sealed class ListRestaurantSettlementsQueryValidator : AbstractValidator<ListRestaurantSettlementsQuery>
{
    public ListRestaurantSettlementsQueryValidator() => RuleFor(query => query.ManagerId).NotEmpty();
}

public sealed class GetRestaurantSettlementQueryValidator : AbstractValidator<GetRestaurantSettlementQuery>
{
    public GetRestaurantSettlementQueryValidator()
    {
        RuleFor(query => query.ManagerId).NotEmpty();
        RuleFor(query => query.Id).NotEmpty().MaximumLength(64);
    }
}

public sealed class GetRestaurantInvoiceQueryValidator : AbstractValidator<GetRestaurantInvoiceQuery>
{
    public GetRestaurantInvoiceQueryValidator()
    {
        RuleFor(query => query.ManagerId).NotEmpty();
        RuleFor(query => query.Id).NotEmpty().MaximumLength(64);
    }
}

public sealed class RestaurantSettlementQueries(RestaurantSettlementReader reader, IRestaurantInvoiceWriter invoices)
    : IQueryHandler<ListRestaurantSettlementsQuery, Result<RestaurantSettlementDto[]>>,
      IQueryHandler<GetRestaurantSettlementQuery, Result<RestaurantSettlementDto>>,
      IQueryHandler<GetRestaurantInvoiceQuery, Result<RestaurantInvoice>>
{
    public async ValueTask<Result<RestaurantSettlementDto[]>> Handle(ListRestaurantSettlementsQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await reader.ListAsync(query.ManagerId, cancellationToken);
    }

    public ValueTask<Result<RestaurantSettlementDto>> Handle(GetRestaurantSettlementQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return GetAsync(query.ManagerId, query.Id, cancellationToken);
    }

    public async ValueTask<Result<RestaurantInvoice>> Handle(GetRestaurantInvoiceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var result = await GetAsync(query.ManagerId, query.Id, cancellationToken);
        return result.IsSuccess
            ? new RestaurantInvoice(invoices.Write(result.Value), $"loghmechi-settlement-{result.Value.Id}.pdf")
            : result.Error;
    }

    private async ValueTask<Result<RestaurantSettlementDto>> GetAsync(Guid managerId, string id, CancellationToken ct)
    {
        var result = await reader.GetAsync(managerId, id, ct);
        if (result.IsFailure)
        {
            return result.Error;
        }

        return result.Value is { } settlement ? settlement : CommonErrors.NotFound;
    }
}

public sealed class RestaurantSettlementReader(IRestaurantCatalog catalog, IRestaurantFinanceOrders orders,
    IRestaurantPayoutInfo payout, IFrozenStatementStore frozen, TimeProvider clock)
{
    public async ValueTask<Result<RestaurantSettlementDto[]>> ListAsync(Guid managerId, CancellationToken ct)
    {
        var restaurantId = await catalog.RestaurantOfManagerAsync(managerId, ct);
        if (restaurantId is null)
        {
            return CommonErrors.Forbidden;
        }

        var open = await ReadOpenAsync(managerId, ct);
        if (open.IsFailure)
        {
            return open.Error;
        }

        var history = await frozen.ListForRestaurantAsync(restaurantId.Value, 25, ct);
        var finalized = history.Select(ToDto);
        return open.Value is { } statement ? finalized.Prepend(statement).ToArray() : finalized.ToArray();
    }

    public async ValueTask<Result<RestaurantSettlementDto?>> GetAsync(Guid managerId, string id, CancellationToken ct)
    {
        var restaurantId = await catalog.RestaurantOfManagerAsync(managerId, ct);
        if (restaurantId is null)
        {
            return CommonErrors.Forbidden;
        }

        if (StringComparer.Ordinal.Equals(restaurantId.Value.ToString("D"), id))
        {
            return await ReadOpenAsync(managerId, ct, id);
        }

        var finalized = Guid.TryParse(id, out var parsed)
            ? await frozen.FindForRestaurantAsync(restaurantId.Value, parsed, ct)
            : null;
        return finalized is null ? CommonErrors.NotFound : ToDto(finalized);
    }

    private static RestaurantSettlementDto ToDto(FrozenRestaurantStatement statement)
        => new(statement.Id.ToString("D"),
            statement.FrozenAt.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            statement.PaidAt is null ? "pending" : "paid", statement.OnlineSales, statement.CashSales, statement.CommissionRate,
            statement.Commission, statement.GrossTotal, statement.CourierFees, statement.RestaurantCash, -statement.CourierRescueDiff,
            statement.DebtCarriedIn, Math.Max(-statement.Net, 0), statement.Net,
            statement.Net switch { > 0 => "due", < 0 => "debt", _ => "zero" }, Math.Max(statement.Net, 0), null, statement.PaidAt, statement.CourierCommission, statement.DebtPayments, statement.CourierRescueDiff)
        {
            AdjustedAt = statement.FrozenAt,
        };

    private async ValueTask<Result<RestaurantSettlementDto?>> ReadOpenAsync(Guid managerId, CancellationToken ct, string? id = null)
    {
        var restaurantId = await catalog.RestaurantOfManagerAsync(managerId, ct);
        if (restaurantId is null)
        {
            return CommonErrors.Forbidden;
        }

        var openId = restaurantId.Value.ToString("D");
        if (id is not null && !StringComparer.Ordinal.Equals(openId, id))
        {
            return CommonErrors.NotFound;
        }

        long online = 0, cash = 0, commission = 0, gross = 0, courierFees = 0, cashHeld = 0, courierCommission = 0, courierRescueDiff = 0;
        decimal weightedRate = 0;
        var hasOrders = false;
        var snapshot = await frozen.ReadDebtSnapshotAsync(restaurantId.Value, null, ct);
        var finalizedOrderIds = snapshot.FinalizedOrders;
        await foreach (var order in orders.StreamAsync(restaurantId.Value, null, clock.GetUtcNow(), includeLines: false, ct)
            .WithCancellation(ct))
        {
            if (finalizedOrderIds.Contains(order.OrderId))
            {
                continue;
            }

            hasOrders = true;
            var amounts = RestaurantAmounts.Calculate(order.ItemsTotal, order.DeliveryFee, order.CustomerPays,
                order.CommissionRate, order.IsCash, order.CashHeldByRestaurant, order.LoghmechiCourier, order.CourierCommissionRate, order.CourierRescueDiff);
            if (order.IsCash)
            {
                cash += amounts.CustomerPays;
            }
            else
            {
                online += amounts.CustomerPays;
            }

            commission += amounts.Commission;
            gross += amounts.GrossTotal;
            weightedRate += amounts.GrossTotal * order.CommissionRate;
            courierFees += amounts.LoghmechiCourierFee;
            courierCommission += amounts.CourierCommission;
            courierRescueDiff += amounts.CourierRescueDiff;
            cashHeld += amounts.CashReceivedByRestaurant;
        }

        var debtPayments = (snapshot.PendingPayments ?? []).Sum(payment => payment.Amount);
        if (!hasOrders && debtPayments == 0)
        {
            return Result<RestaurantSettlementDto?>.Success(null);
        }

        var debtCarriedIn = snapshot.Accounts.Sum(row => row.Outstanding);
        var net = gross - commission - courierFees - cashHeld - courierCommission - courierRescueDiff - debtCarriedIn + debtPayments;
        var account = await payout.ForManagerAsync(managerId, ct);
        // The title is "current period" in Persian.
        return new RestaurantSettlementDto(openId, "\u062F\u0648\u0631\u0647\u200C\u06CC \u062C\u0627\u0631\u06CC", "open", online, cash,
            gross == 0 ? 0 : Math.Round(weightedRate / gross, 2), commission, gross, courierFees, cashHeld,
            -courierRescueDiff, debtCarriedIn, Math.Max(-net, 0), net, net switch { > 0 => "due", < 0 => "debt", _ => "zero" },
            Math.Max(net, 0), account?.ShebaMasked, null, courierCommission, debtPayments, courierRescueDiff)
        {
            AdjustedAt = clock.GetUtcNow(),
        };
    }
}

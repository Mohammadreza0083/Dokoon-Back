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
    decimal CommissionPercent, long CommissionAmount, long GrossTotal, long DokoonCourierFees,
    long CashReceivedByRestaurant, long Adjustments, long DebtCarriedIn, long DebtCarriedOut, long Net, string NetKind,
    long NetPayable,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ShebaMasked,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? PaidAt);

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
        var result = await reader.ReadOpenAsync(query.ManagerId, cancellationToken);
        if (result.IsFailure)
        {
            return result.Error;
        }

        return result.Value is { } settlement ? new[] { settlement } : Array.Empty<RestaurantSettlementDto>();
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
            ? new RestaurantInvoice(invoices.Write(result.Value), $"dokoon-settlement-{result.Value.Id}.pdf")
            : result.Error;
    }

    private async ValueTask<Result<RestaurantSettlementDto>> GetAsync(Guid managerId, string id, CancellationToken ct)
    {
        var result = await reader.ReadOpenAsync(managerId, ct, id);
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
    public async ValueTask<Result<RestaurantSettlementDto?>> ReadOpenAsync(Guid managerId, CancellationToken ct, string? id = null)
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

        long online = 0, cash = 0, commission = 0, gross = 0, courierFees = 0, cashHeld = 0;
        decimal weightedRate = 0;
        var hasOrders = false;
        var finalizedOrderIds = await frozen.FinalizedOrdersAsync(restaurantId.Value, ct);
        await foreach (var order in orders.StreamAsync(restaurantId.Value, null, clock.GetUtcNow(), includeLines: false, ct)
            .WithCancellation(ct))
        {
            if (finalizedOrderIds.Contains(order.OrderId))
            {
                continue;
            }

            hasOrders = true;
            var amounts = RestaurantAmounts.Calculate(order.ItemsTotal, order.DeliveryFee, order.CustomerPays,
                order.CommissionRate, order.IsCash, order.CashHeldByRestaurant, order.DokoonCourier);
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
            courierFees += amounts.DokoonCourierFee;
            cashHeld += amounts.CashReceivedByRestaurant;
        }

        if (!hasOrders)
        {
            return Result<RestaurantSettlementDto?>.Success(null);
        }

        var net = gross - commission - courierFees - cashHeld;
        var account = await payout.ForManagerAsync(managerId, ct);
        return new RestaurantSettlementDto(openId, "Open settlement", "open", online, cash,
            gross == 0 ? 0 : Math.Round(weightedRate / gross, 2), commission, gross, courierFees, cashHeld,
            0, 0, Math.Max(-net, 0), net, net switch { > 0 => "due", < 0 => "debt", _ => "zero" },
            Math.Max(net, 0), account?.ShebaMasked, null);
    }
}

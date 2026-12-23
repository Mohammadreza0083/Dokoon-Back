using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Finance.Domain;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Finance.Application;

public sealed record DebtSnapshot(IReadOnlySet<Guid> FinalizedOrders, IReadOnlyDictionary<Guid, long> CarriedByCity);

public interface IFrozenStatementStore
{
    Task LockAsync(Guid id, CancellationToken ct);
    Task<DebtSnapshot> ReadDebtSnapshotAsync(Guid restaurantId, CancellationToken ct);
    Task<IReadOnlySet<Guid>> FinalizedOrdersAsync(Guid restaurantId, CancellationToken ct);
    Task<long> OutstandingDebtAsync(Guid restaurantId, Guid cityId, CancellationToken ct);
    void Add(FrozenRestaurantStatement statement, IReadOnlyList<Guid> orderIds);
    Task<IReadOnlyList<FrozenRestaurantStatement>> ListForRestaurantAsync(Guid restaurantId, int take, CancellationToken ct);
    Task<FrozenRestaurantStatement?> FindForRestaurantAsync(Guid restaurantId, Guid id, CancellationToken ct);
    Task<FrozenRestaurantStatement?> FindAsync(Guid id, Guid? cityId, CancellationToken ct);
    Task<(int Total, IReadOnlyList<FrozenRestaurantStatement> Items)> ListDebtsAsync(Guid? cityId, string? search,
        int skip, int take, CancellationToken ct);
    Task<(int Total, IReadOnlyList<FrozenRestaurantStatement> Items)> ListAsync(Guid? cityId, string? status, string? search,
        int skip, int take, CancellationToken ct);
}

public sealed record FrozenStatementDto(Guid Id, Guid RestaurantId, Guid CityId, string Kind, string Name, string Period,
    string Status, int OrderCount, long GrossTotal, long OnlineSales, long CashSales, long Commission, long DokoonCourierFee,
    long CashHeld, long PreviousBalance, long Carried, long Net, DateTimeOffset? PaidAt);
public sealed record FrozenStatementPage(int Page, int PageSize, int Total, IReadOnlyList<FrozenStatementDto> Items);

public sealed record FreezeRestaurantStatementCommand(Guid ActorUserId, Guid RestaurantId, Guid CityId, string? Reason, string? Password)
    : ICommand<Result<FrozenStatementDto>>, IAdminRequest
{
    public string Permission => FinanceAdminPolicy.Manage;
}

public sealed record ConfirmRestaurantStatementPaidCommand(Guid ActorUserId, Guid Id, string? Reason, string? Password)
    : ICommand<Result<FrozenStatementDto>>, IAdminRequest
{
    public string Permission => FinanceAdminPolicy.Manage;
}

public sealed record ListFrozenStatementsQuery(Guid ActorUserId, Guid? CityId, string? Kind, string? Status, string? Search,
    int Page, int PageSize) : IQuery<Result<FrozenStatementPage>>, IAdminRequest
{
    public string Permission => FinanceAdminPolicy.Manage;
}

public sealed class FreezeRestaurantStatementValidator : AbstractValidator<FreezeRestaurantStatementCommand>
{
    public FreezeRestaurantStatementValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.RestaurantId).NotEmpty();
        RuleFor(command => command.CityId).NotEmpty();
        RuleFor(command => command.Reason).Must(reason => reason?.Trim().Length is >= 10 and <= 500);
        RuleFor(command => command.Password).NotEmpty().MaximumLength(128);
    }
}

public sealed class ConfirmRestaurantStatementPaidValidator : AbstractValidator<ConfirmRestaurantStatementPaidCommand>
{
    public ConfirmRestaurantStatementPaidValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Reason).Must(reason => reason?.Trim().Length is >= 10 and <= 500);
        RuleFor(command => command.Password).NotEmpty().MaximumLength(128);
    }
}

public sealed class ListFrozenStatementsValidator : AbstractValidator<ListFrozenStatementsQuery>
{
    public ListFrozenStatementsValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.CityId).NotEqual(Guid.Empty);
        RuleFor(query => query.Kind).Must(kind => kind is "RESTAURANT" or "COURIER");
        RuleFor(query => query.Status).Must(status => status is null or "PENDING" or "DEBTOR" or "PAID");
        RuleFor(query => query.Search).MaximumLength(80);
        RuleFor(query => query.Page).InclusiveBetween(1, int.MaxValue / 100);
        RuleFor(query => query.PageSize).InclusiveBetween(1, 100);
    }
}

public sealed class FrozenStatementHandler(IAdminCityScope scopes, IAdminRiskConfirmation confirmation, IFrozenStatementStore store,
    IRestaurantFinanceOrders orders, TimeProvider clock)
    : ICommandHandler<FreezeRestaurantStatementCommand, Result<FrozenStatementDto>>,
      ICommandHandler<ConfirmRestaurantStatementPaidCommand, Result<FrozenStatementDto>>,
      IQueryHandler<ListFrozenStatementsQuery, Result<FrozenStatementPage>>
{
    private static readonly Error NoOrders = new("NO_ELIGIBLE_ORDERS",
        "There are no previously unfinalized eligible orders for this city and restaurant.", ErrorKind.Conflict);
    private static readonly Error CourierLedgerUnavailable = new("SETTLEMENTS_UNAVAILABLE",
        "Courier statements are not yet available.", ErrorKind.Conflict);

    public async ValueTask<Result<FrozenStatementDto>> Handle(FreezeRestaurantStatementCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var scope = await scopes.GetAsync(command.ActorUserId, cancellationToken);
        if (scope is null || !scope.Allows(command.CityId))
        {
            return CommonErrors.Forbidden;
        }

        var verified = await confirmation.VerifyAsync(command.ActorUserId, command.Password!, cancellationToken);
        if (verified.IsFailure)
        {
            return verified.Error;
        }

        await store.LockAsync(command.RestaurantId, cancellationToken);
        var usedOrders = await store.FinalizedOrdersAsync(command.RestaurantId, cancellationToken);
        var now = clock.GetUtcNow();
        var rows = new List<FrozenOrder>();
        string name = "";
        await foreach (var order in orders.StreamAsync(command.RestaurantId, null, now, includeLines: false, cancellationToken)
            .WithCancellation(cancellationToken))
        {
            if (order.CityId != command.CityId || order.OrderId == Guid.Empty || usedOrders.Contains(order.OrderId))
            {
                continue;
            }

            name = order.RestaurantName;
            var amount = RestaurantAmounts.Calculate(order.ItemsTotal, order.DeliveryFee, order.CustomerPays,
                order.CommissionRate, order.IsCash, order.CashHeldByRestaurant, order.DokoonCourier);
            rows.Add(new FrozenOrder(order.OrderId, amount.GrossTotal, amount.Commission,
                order.IsCash ? 0 : order.CustomerPays, order.IsCash ? order.CustomerPays : 0,
                amount.DokoonCourierFee, amount.CashReceivedByRestaurant, order.CommissionRate));
        }

        if (rows.Count == 0)
        {
            return NoOrders;
        }

        var previousDebt = await store.OutstandingDebtAsync(command.RestaurantId, command.CityId, cancellationToken);
        var statement = FrozenRestaurantStatement.Freeze(command.RestaurantId, command.CityId, name,
            command.ActorUserId, now, command.Reason!.Trim(), rows, previousDebt);
        store.Add(statement, rows.Select(order => order.OrderId).ToArray());
        return ToDto(statement);
    }

    public async ValueTask<Result<FrozenStatementDto>> Handle(ConfirmRestaurantStatementPaidCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var scope = await scopes.GetAsync(command.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var verified = await confirmation.VerifyAsync(command.ActorUserId, command.Password!, cancellationToken);
        if (verified.IsFailure)
        {
            return verified.Error;
        }

        await store.LockAsync(command.Id, cancellationToken);
        var statement = await store.FindAsync(command.Id, scope.CityId, cancellationToken);
        if (statement is null)
        {
            return CommonErrors.NotFound;
        }

        var paid = statement.ConfirmPaid(command.ActorUserId, command.Reason!.Trim(), clock.GetUtcNow());
        return paid.IsSuccess ? ToDto(statement) : paid.Error;
    }

    public async ValueTask<Result<FrozenStatementPage>> Handle(ListFrozenStatementsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var scope = await scopes.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null || query.CityId is { } requested && !scope.Allows(requested))
        {
            return CommonErrors.Forbidden;
        }

        if (query.Kind == "COURIER")
        {
            return CourierLedgerUnavailable;
        }

        var (total, rows) = await store.ListAsync(scope.CityId ?? query.CityId, query.Status, query.Search?.Trim(),
            (query.Page - 1) * query.PageSize, query.PageSize, cancellationToken);
        return new FrozenStatementPage(query.Page, query.PageSize, total, rows.Select(row => ToDto(row)).ToArray());
    }

    private static FrozenStatementDto ToDto(FrozenRestaurantStatement statement)
        => new(statement.Id, statement.RestaurantId, statement.CityId, "RESTAURANT", statement.Name,
            statement.FrozenAt.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            statement.PaidAt is not null ? "PAID" : statement.Net < 0 ? "DEBTOR" : "PENDING", statement.OrderCount, statement.GrossTotal,
            statement.OnlineSales, statement.CashSales, statement.Commission, statement.CourierFees,
            statement.RestaurantCash, statement.DebtCarriedIn, Math.Max(-statement.Net, 0), statement.Net, statement.PaidAt);
}

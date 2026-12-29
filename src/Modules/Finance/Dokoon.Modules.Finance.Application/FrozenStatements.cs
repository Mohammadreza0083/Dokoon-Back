using System.Text.Json.Serialization;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Finance.Domain;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Finance.Application;

public sealed record PayoutApprovalPolicy(long Threshold);

public sealed record DebtAccount(Guid RestaurantId, Guid CityId, string Name, long Outstanding,
    DateTimeOffset LastActivityAt, DateTimeOffset? LastOffsetAt);

public sealed record DebtPaymentBalance(Guid RestaurantId, Guid CityId, long Amount, DateTimeOffset PaidAt);

public sealed record DebtSnapshot(IReadOnlySet<Guid> FinalizedOrders, IReadOnlyList<DebtAccount> Accounts,
    IReadOnlyList<DebtPaymentBalance>? PendingPayments = null);

public interface IFrozenStatementStore
{
    Task LockAsync(Guid id, CancellationToken ct);
    Task<DebtSnapshot> ReadDebtSnapshotAsync(Guid? restaurantId, Guid? cityId, CancellationToken ct);
    Task<IReadOnlySet<Guid>> FinalizedOrdersAsync(Guid restaurantId, CancellationToken ct);
    Task<long> OutstandingDebtAsync(Guid restaurantId, Guid cityId, CancellationToken ct);
    Task<IReadOnlyList<DebtPayment>> PendingDebtPaymentsAsync(Guid restaurantId, Guid cityId, CancellationToken ct);
    void Add(FrozenRestaurantStatement statement, IReadOnlyList<Guid> orderIds);
    Task<IReadOnlyList<FrozenRestaurantStatement>> ListForRestaurantAsync(Guid restaurantId, int take, CancellationToken ct);
    Task<FrozenRestaurantStatement?> FindForRestaurantAsync(Guid restaurantId, Guid id, CancellationToken ct);
    Task<FrozenRestaurantStatement?> FindAsync(Guid id, Guid? cityId, CancellationToken ct);
    Task<(int Total, IReadOnlyList<FrozenRestaurantStatement> Items)> ListAsync(Guid? cityId, string? status, string? search,
        int skip, int take, CancellationToken ct);
}

public sealed record FrozenStatementDto(
    Guid Id,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? RestaurantId,
    Guid CityId, string Kind, string Name, string Period, string Status,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? OrderCount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? GrossTotal,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? OnlineSales,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? CashSales,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? Commission,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? LoghmechiCourierFee,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? CashHeld,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? PreviousBalance,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? Carried,
    long Net, DateTimeOffset? PaidAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? BeneficiaryId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? IsFleet = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? Earned = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? CashInHand = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? DeliveryCount = null, long? CourierCommission = null,
    bool RequiresSecondApproval = false, Guid? FirstApprovedBy = null, DateTimeOffset? FirstApprovedAt = null, long? CourierRescueDiff = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? DebtPayments { get; init; }
    public string HolderName { get; init; } = string.Empty;
    public string Bank { get; init; } = string.Empty;
    public string? ShebaMasked { get; init; }

    /// <summary>Null when the statement has a verified account and its bank fields can be copied.</summary>
    public string? BankCopyBlockedReason { get; init; } = SettlementBankCopy.BlockedReason;

    [JsonIgnore]
    public Guid? PayoutAccountId { get; init; }
}
public sealed record FrozenStatementPage(int Page, int PageSize, int Total, IReadOnlyList<FrozenStatementDto> Items);

public sealed record FreezeRestaurantStatementCommand(Guid ActorUserId, Guid RestaurantId, Guid CityId, string? Reason, string? Password)
    : ICommand<Result<FrozenStatementDto>>, IAdminRequest
{
    public string Permission => FinanceAdminPolicy.Manage;
}

public sealed record ConfirmFrozenStatementPaidCommand(Guid ActorUserId, Guid Id, string? Reason, string? Password)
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

public sealed class ConfirmFrozenStatementPaidValidator : AbstractValidator<ConfirmFrozenStatementPaidCommand>
{
    public ConfirmFrozenStatementPaidValidator()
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
    IRestaurantFinanceOrders orders, TimeProvider clock, ICourierStatementLedger courierStatements, ICourierStatementBeneficiaries beneficiaries, PayoutApprovalPolicy payoutPolicy, IAdminAuditLog audit,
    IPayoutAccounts accounts)
    : ICommandHandler<FreezeRestaurantStatementCommand, Result<FrozenStatementDto>>,
      ICommandHandler<ConfirmFrozenStatementPaidCommand, Result<FrozenStatementDto>>,
      IQueryHandler<ListFrozenStatementsQuery, Result<FrozenStatementPage>>
{
    private static readonly Error NoOrders = new("NO_ELIGIBLE_ORDERS",
        "There are no previously unfinalized eligible orders of a closed settlement period for this city and restaurant.", ErrorKind.Conflict);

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
        var closedUntil = SettlementPeriod.At(now).From;
        var rows = new List<FrozenOrder>();
        string name = "";
        await foreach (var order in orders.StreamAsync(command.RestaurantId, null, closedUntil, includeLines: false, cancellationToken)
            .WithCancellation(cancellationToken))
        {
            if (order.CityId != command.CityId || order.OrderId == Guid.Empty || usedOrders.Contains(order.OrderId))
            {
                continue;
            }

            name = order.RestaurantName;
            var amount = RestaurantAmounts.Calculate(order.ItemsTotal, order.DeliveryFee, order.CustomerPays,
                order.CommissionRate, order.IsCash, order.CashHeldByRestaurant, order.LoghmechiCourier, order.CourierCommissionRate, order.CourierRescueDiff);
            rows.Add(new FrozenOrder(order.OrderId, amount.GrossTotal, amount.Commission,
                order.IsCash ? 0 : order.CustomerPays, order.IsCash ? order.CustomerPays : 0,
                amount.LoghmechiCourierFee, amount.CashReceivedByRestaurant, order.CommissionRate, amount.CourierCommission, amount.CourierRescueDiff));
        }

        var payments = await store.PendingDebtPaymentsAsync(command.RestaurantId, command.CityId, cancellationToken);
        if (rows.Count == 0 && payments.Count == 0)
        {
            return NoOrders;
        }

        // A payment can close the carry even if there are no newly delivered orders.
        if (rows.Count == 0)
        {
            var snapshot = await store.ReadDebtSnapshotAsync(command.RestaurantId, command.CityId, cancellationToken);
            name = snapshot.Accounts.Count > 0 ? snapshot.Accounts[0].Name : "Restaurant";
        }

        var previousDebt = await store.OutstandingDebtAsync(command.RestaurantId, command.CityId, cancellationToken);
        var statement = FrozenRestaurantStatement.Freeze(command.RestaurantId, command.CityId, name,
            command.ActorUserId, now, command.Reason!.Trim(), rows, previousDebt, payments.Sum(payment => payment.Amount));
        foreach (var payment in payments)
        {
            payment.IncludeIn(statement.Id);
        }
        statement.UsePayoutAccount(await accounts.CurrentAsync(
            new PayoutBeneficiary(PayoutBeneficiaryKind.Restaurant, command.RestaurantId), cancellationToken));
        store.Add(statement, rows.Select(order => order.OrderId).ToArray());
        return await accounts.DescribeAsync(ToDto(statement, payoutPolicy.Threshold), cancellationToken);
    }

    public async ValueTask<Result<FrozenStatementDto>> Handle(ConfirmFrozenStatementPaidCommand command,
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
        var now = clock.GetUtcNow();
        if (statement is null)
        {
            var prior = await courierStatements.FindAsync(command.Id, scope.CityId, cancellationToken);
            if (prior is null)
            {
                return CommonErrors.NotFound;
            }

            var account = prior.PayoutAccountId ?? await accounts.CurrentAsync(
                CourierStatementPresentation.PayoutBeneficiary(prior.BeneficiaryId, prior.IsFleet), cancellationToken);
            if (account is null && prior is { PaidAt: null, Amount: > 0 })
            {
                return SettlementBankCopy.Unavailable;
            }

            var valid = await ValidFirstApproverAsync(prior.FirstApprovedBy, prior.FirstApprovedAt, prior.CityId, cancellationToken);
            var courier = await courierStatements.ConfirmPaidAsync(command.Id, scope.CityId, command.ActorUserId,
                now, command.Reason!.Trim(), cancellationToken, payoutPolicy.Threshold, valid, account);
            if (courier.IsFailure)
            {
                return courier.Error;
            }

            await AuditApprovalAsync(command, prior.PaidAt, prior.FirstApprovedBy,
                courier.Value.PaidAt, courier.Value.FirstApprovedBy, cancellationToken);
            return await accounts.DescribeAsync(
                await CourierStatementPresentation.MapAsync(courier.Value, beneficiaries, cancellationToken, payoutPolicy.Threshold), cancellationToken);
        }

        // A statement frozen before the account was checked takes the verified account now, never an unchecked one.
        statement.UsePayoutAccount(statement.PayoutAccountId ?? await accounts.CurrentAsync(
            new PayoutBeneficiary(PayoutBeneficiaryKind.Restaurant, statement.RestaurantId), cancellationToken));
        if (statement is { PayoutAccountId: null, PaidAt: null, Net: > 0 })
        {
            return SettlementBankCopy.Unavailable;
        }

        var first = statement.FirstApprovedBy;
        var alreadyPaid = statement.PaidAt;
        var validFirst = await ValidFirstApproverAsync(first, statement.FirstApprovedAt, statement.CityId, cancellationToken);
        var paid = statement.ConfirmPaid(command.ActorUserId, command.Reason!.Trim(), now, payoutPolicy.Threshold, validFirst);
        if (paid.IsFailure)
        {
            return paid.Error;
        }

        await AuditApprovalAsync(command, alreadyPaid, first, statement.PaidAt, statement.FirstApprovedBy, cancellationToken);
        return await accounts.DescribeAsync(ToDto(statement, payoutPolicy.Threshold), cancellationToken);
    }

    private async Task<Guid?> ValidFirstApproverAsync(Guid? first, DateTimeOffset? approvedAt, Guid city, CancellationToken ct)
        => first is { } admin && approvedAt is { } at && (await scopes.GetAsync(admin, ct))?.Allows(city) == true
            && !await audit.HasAdminStatusChangedSinceAsync(admin, at, ct) ? admin : null;

    private async Task AuditApprovalAsync(ConfirmFrozenStatementPaidCommand command, DateTimeOffset? previousPaidAt,
        Guid? previousFirst, DateTimeOffset? paidAt, Guid? first, CancellationToken ct)
    {
        var action = previousPaidAt is null && paidAt is not null ? "settlement.payout.confirmed"
            : previousFirst != first && first == command.ActorUserId ? "settlement.payout.requested" : null;
        if (action is not null)
        {
            await audit.WriteAsync(command.ActorUserId, action, command.Id.ToString("D"), ct);
        }
    }

    public async ValueTask<Result<FrozenStatementPage>> Handle(ListFrozenStatementsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var scope = await scopes.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null || query.CityId is { } requested && !scope.Allows(requested))
        {
            return CommonErrors.Forbidden;
        }

        var cityId = scope.CityId ?? query.CityId;
        if (query.Kind == "COURIER")
        {
            var courierPage = await courierStatements.ListAsync(cityId, query.Status?.ToLowerInvariant(), query.Search?.Trim(),
                query.Page, query.PageSize, cancellationToken);
            var ids = courierPage.Items.Select(CourierStatementPresentation.Beneficiary).Distinct().ToArray();
            var names = await beneficiaries.DisplayNamesAsync(ids, cancellationToken);
            var couriers = courierPage.Items.Select(row => CourierStatementPresentation.Map(row, names, payoutPolicy.Threshold)).ToArray();
            return new FrozenStatementPage(query.Page, query.PageSize, courierPage.Total, await accounts.DescribeAsync(couriers, cancellationToken));
        }

        var (total, rows) = await store.ListAsync(cityId, query.Status, query.Search?.Trim(),
            (query.Page - 1) * query.PageSize, query.PageSize, cancellationToken);
        var restaurants = rows.Select(row => ToDto(row, payoutPolicy.Threshold)).ToArray();
        return new FrozenStatementPage(query.Page, query.PageSize, total, await accounts.DescribeAsync(restaurants, cancellationToken));
    }

    internal static FrozenStatementDto ToDto(FrozenRestaurantStatement statement)
        => ToDto(statement, PayoutApproval.DefaultThreshold);

    private static FrozenStatementDto ToDto(FrozenRestaurantStatement statement, long threshold)
        => new(statement.Id, statement.RestaurantId, statement.CityId, "RESTAURANT", statement.Name,
            statement.FrozenAt.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            statement.PaidAt is not null ? "PAID" : statement.Net < 0 ? "DEBTOR" : "PENDING", statement.OrderCount, statement.GrossTotal,
            statement.OnlineSales, statement.CashSales, statement.Commission, statement.CourierFees,
            statement.RestaurantCash, statement.DebtCarriedIn, Math.Max(-statement.Net, 0), statement.Net, statement.PaidAt, CourierCommission: statement.CourierCommission, CourierRescueDiff: statement.CourierRescueDiff,
            RequiresSecondApproval: statement.PaidAt is null && PayoutApproval.RequiresSecond(statement.Net, threshold, statement.FirstApprovedBy),
            FirstApprovedBy: statement.FirstApprovedBy, FirstApprovedAt: statement.FirstApprovedAt)
        {
            PayoutAccountId = statement.PayoutAccountId,
            DebtPayments = statement.DebtPayments,
        };
}

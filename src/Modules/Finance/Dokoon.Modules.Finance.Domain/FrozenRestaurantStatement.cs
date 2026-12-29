using Dokoon.SharedKernel;

namespace Dokoon.Modules.Finance.Domain;

public sealed record FrozenOrder(Guid OrderId, long Gross, long Commission, long OnlineSales, long CashSales,
    long LoghmechiCourierFees, long RestaurantCash, decimal CommissionRate = 0, long CourierCommission = 0, long CourierRescueDiff = 0);

/// <summary>The identifier identifies a single immutable set of orders and its exact amounts.</summary>
public sealed class FrozenRestaurantStatement
{
    private FrozenRestaurantStatement() { }

    public Guid Id { get; private set; }
    public Guid RestaurantId { get; private set; }
    public Guid CityId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public DateTimeOffset FrozenAt { get; private set; }
    public Guid FrozenBy { get; private set; }
    public string FreezeReason { get; private set; } = string.Empty;
    public int OrderCount { get; private set; }
    public long GrossTotal { get; private set; }
    public decimal CommissionRate { get; private set; }
    public long Commission { get; private set; }
    public long OnlineSales { get; private set; }
    public long CashSales { get; private set; }
    public long CourierFees { get; private set; }
    public long CourierCommission { get; private set; }
    public long CourierRescueDiff { get; private set; }
    public long RestaurantCash { get; private set; }
    public long DebtCarriedIn { get; private set; }
    public long DebtPayments { get; private set; }
    public long Net { get; private set; }
    public DateTimeOffset? PaidAt { get; private set; }
    public Guid? PaidBy { get; private set; }
    public string? PayoutReason { get; private set; }
    public Guid? FirstApprovedBy { get; private set; }
    public DateTimeOffset? FirstApprovedAt { get; private set; }
    public string? FirstApprovalReason { get; private set; }

    /// <summary>The verified bank account, fixed when the statement is frozen or, if there was none, at the first payout step.</summary>
    public Guid? PayoutAccountId { get; private set; }

    public static FrozenRestaurantStatement Freeze(Guid restaurantId, Guid cityId, string name, Guid actorId, DateTimeOffset at, string reason,
        IReadOnlyList<FrozenOrder> orders, long debtCarriedIn, long debtPayments = 0)
    {
        ArgumentNullException.ThrowIfNull(orders);
        var gross = orders.Sum(order => order.Gross);
        var commission = orders.Sum(order => order.Commission);
        var courierFees = orders.Sum(order => order.LoghmechiCourierFees);
        var paidToRestaurant = orders.Sum(order => order.RestaurantCash);
        return new FrozenRestaurantStatement
        {
            Id = Ids.New(),
            RestaurantId = restaurantId,
            CityId = cityId,
            Name = name,
            FrozenAt = at,
            FrozenBy = actorId,
            FreezeReason = reason,
            OrderCount = orders.Count,
            GrossTotal = gross,
            CommissionRate = gross == 0 ? 0 : Math.Round(orders.Sum(order => order.Gross * order.CommissionRate) / gross, 2),
            Commission = commission,
            OnlineSales = orders.Sum(order => order.OnlineSales),
            CashSales = orders.Sum(order => order.CashSales),
            CourierFees = courierFees,
            CourierCommission = orders.Sum(order => order.CourierCommission),
            CourierRescueDiff = orders.Sum(order => order.CourierRescueDiff),
            RestaurantCash = paidToRestaurant,
            DebtCarriedIn = debtCarriedIn,
            DebtPayments = debtPayments,
            Net = gross - commission - courierFees - paidToRestaurant - debtCarriedIn - orders.Sum(order => order.CourierCommission) - orders.Sum(order => order.CourierRescueDiff) + debtPayments,
        };
    }

    /// <summary>Keeps the verified account this statement is paid to; the first one stays.</summary>
    public void UsePayoutAccount(Guid? accountId) => PayoutAccountId ??= accountId;

    public Result ConfirmPaid(Guid actorId, string reason, DateTimeOffset at,
        long threshold = PayoutApproval.DefaultThreshold, Guid? validFirstApprover = null)
    {
        if (PaidAt is not null)
        {
            return new Error("ALREADY_RECORDED", "Payment was already recorded for this statement.", ErrorKind.Conflict);
        }

        if (Net <= 0)
        {
            return new Error("NOT_PAYABLE", "The frozen statement has no payable amount.", ErrorKind.Conflict);
        }

        if (PayoutApproval.RequiresSecond(Net, threshold, FirstApprovedBy))
        {
            if (FirstApprovedBy == actorId)
            {
                return PayoutApproval.SecondApproverRequired;
            }

            if (FirstApprovedBy is null || FirstApprovedBy != validFirstApprover)
            {
                FirstApprovedBy = actorId;
                FirstApprovedAt = at;
                FirstApprovalReason = reason;
                return Result.Success();
            }
        }

        PaidAt = at;
        PaidBy = actorId;
        PayoutReason = reason;
        return Result.Success();
    }
}

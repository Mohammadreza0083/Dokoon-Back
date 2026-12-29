using Dokoon.SharedKernel;

namespace Dokoon.Modules.Dispatch.Domain.Finance;

public static class CourierBalance
{
    public static long Calculate(long earnings, long cashHeld) => checked(earnings - cashHeld);
}

/// <summary>A recorded settlement for one independent courier or fleet. A fleet is the beneficiary
/// for deliveries completed under its assignment, even if a driver later changes fleets.</summary>
public sealed class CourierSettlement
{
    private static readonly Error Empty = new("STATEMENT_EMPTY",
        "No eligible deliveries are available to freeze.", ErrorKind.Conflict);
    private static readonly Error NotPayable = new("STATEMENT_NOT_PAYABLE",
        "Only a frozen statement with a positive amount can be confirmed.", ErrorKind.Conflict);

    private CourierSettlement() { }

    public Guid Id { get; private set; }
    public Guid BeneficiaryId { get; private set; }
    public bool IsFleet { get; private set; }
    public DateOnly PeriodStart { get; private set; }
    public DateOnly PeriodEnd { get; private set; }
    public long Amount { get; private set; }
    public string ShebaMasked { get; private set; } = string.Empty;
    public DateTimeOffset? PaidAt { get; private set; }
    public Guid? CityId { get; private set; }
    public long Earnings { get; private set; }
    public long CashCollected { get; private set; }
    public int DeliveryCount { get; private set; }
    public DateTimeOffset? FrozenAt { get; private set; }
    public Guid? FrozenBy { get; private set; }
    public string? FreezeReason { get; private set; }
    public Guid? PaidBy { get; private set; }
    public string? ConfirmationReason { get; private set; }
    public Guid? FirstApprovedBy { get; private set; }
    public DateTimeOffset? FirstApprovedAt { get; private set; }
    public string? FirstApprovalReason { get; private set; }

    /// <summary>The verified bank account, fixed when the statement is frozen or, if there was none, at the first payout step.</summary>
    public Guid? PayoutAccountId { get; private set; }

    public static Result<CourierSettlement> Freeze(Guid beneficiaryId, bool isFleet, Guid cityId, DateOnly start,
        Guid actor, DateTimeOffset now, string reason, IReadOnlyList<CourierStatementLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (beneficiaryId == Guid.Empty || cityId == Guid.Empty || actor == Guid.Empty || !ValidReason(reason)
            || start.DayNumber > DateOnly.MaxValue.DayNumber - 6)
        {
            return CommonErrors.BadRequest;
        }

        if (lines.Count == 0)
        {
            return Empty;
        }

        long earnings = lines.Sum(line => line.Earnings);
        long cash = lines.Sum(line => line.CashCollected);
        return new CourierSettlement
        {
            Id = Ids.New(),
            BeneficiaryId = beneficiaryId,
            IsFleet = isFleet,
            CityId = cityId,
            PeriodStart = start,
            PeriodEnd = start.AddDays(6),
            Earnings = earnings,
            CashCollected = cash,
            Amount = CourierBalance.Calculate(earnings, cash),
            DeliveryCount = lines.Count,
            FrozenAt = now.ToUniversalTime(),
            FrozenBy = actor,
            FreezeReason = reason.Trim(),
        };
    }

    /// <summary>Keeps the verified account this statement is paid to; the first one stays.</summary>
    public void UsePayoutAccount(Guid? accountId) => PayoutAccountId ??= accountId;

    public Result ConfirmPaid(Guid actor, DateTimeOffset now, string reason,
        long threshold = PayoutApproval.DefaultThreshold, Guid? validFirstApprover = null)
    {
        if (FrozenAt is not { } frozen || Amount <= 0)
        {
            return NotPayable;
        }

        if (actor == Guid.Empty || now < frozen || !ValidReason(reason))
        {
            return CommonErrors.BadRequest;
        }

        if (PaidAt is null)
        {
            if (PayoutApproval.RequiresSecond(Amount, threshold, FirstApprovedBy))
            {
                if (FirstApprovedBy == actor)
                {
                    return PayoutApproval.SecondApproverRequired;
                }

                if (FirstApprovedBy is null || FirstApprovedBy != validFirstApprover)
                {
                    FirstApprovedBy = actor;
                    FirstApprovedAt = now.ToUniversalTime();
                    FirstApprovalReason = reason.Trim();
                    return Result.Success();
                }
            }

            PaidAt = now.ToUniversalTime();
            PaidBy = actor;
            ConfirmationReason = reason.Trim();
        }

        return Result.Success();
    }

    private static bool ValidReason(string? reason) => !string.IsNullOrWhiteSpace(reason) && reason.Trim().Length <= 500;

    public static CourierSettlement Pending(Guid beneficiaryId, bool isFleet, DateOnly start, long amount, string shebaLastFour)
    {
        ArgumentException.ThrowIfNullOrEmpty(shebaLastFour);
        ArgumentOutOfRangeException.ThrowIfEqual(beneficiaryId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        if (shebaLastFour.Length != 4 || !shebaLastFour.All(char.IsAsciiDigit))
        {
            throw new ArgumentException("A four-digit account suffix is required.", nameof(shebaLastFour));
        }

        return new CourierSettlement
        {
            Id = Ids.New(),
            BeneficiaryId = beneficiaryId,
            IsFleet = isFleet,
            PeriodStart = start,
            PeriodEnd = start.AddDays(6),
            Amount = amount,
            ShebaMasked = "\u2022\u2022\u2022\u2022" + shebaLastFour,
        };
    }

    public void RecordPayment(DateTimeOffset paidAt)
    {
        if (FrozenAt is not null)
        {
            throw new InvalidOperationException("A frozen statement requires exact-version confirmation.");
        }

        PaidAt ??= paidAt;
    }
}

/// <summary>One completed delivery accounted for by a settlement. A delivery may be settled once.</summary>
public sealed record CourierSettlementDelivery(Guid DeliveryJobId, Guid SettlementId, long? Earnings = null,
    long? CashCollected = null);

public sealed record CourierStatementLine(Guid DeliveryJobId, long Earnings, long CashCollected);

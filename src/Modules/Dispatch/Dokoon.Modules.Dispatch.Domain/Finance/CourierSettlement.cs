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
    private CourierSettlement() { }

    public Guid Id { get; private set; }
    public Guid BeneficiaryId { get; private set; }
    public bool IsFleet { get; private set; }
    public DateOnly PeriodStart { get; private set; }
    public DateOnly PeriodEnd { get; private set; }
    public long Amount { get; private set; }
    public string ShebaMasked { get; private set; } = string.Empty;
    public DateTimeOffset? PaidAt { get; private set; }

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

    public void RecordPayment(DateTimeOffset paidAt) => PaidAt ??= paidAt;
}

/// <summary>One completed delivery accounted for by a settlement. A delivery may be settled once.</summary>
public sealed record CourierSettlementDelivery(Guid DeliveryJobId, Guid SettlementId);

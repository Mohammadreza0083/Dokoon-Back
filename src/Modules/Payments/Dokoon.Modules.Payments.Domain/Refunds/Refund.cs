using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Domain.Refunds;

public enum RefundStatus { Pending, ManualRequired, Succeeded, Failed }

public sealed class Refund : AggregateRoot<Guid>
{
    private Refund()
    {
    }

    public Guid PaymentId { get; private set; }
    public Guid OrderId { get; private set; }
    public long AmountToman { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public RefundStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public string? BankReference { get; private set; }
    public Guid? CompletedByAdminUserId { get; private set; }
    public string? FailureReason { get; private set; }

    public static Refund Request(Guid paymentId, Guid orderId, long amountToman, string reason, DateTimeOffset now)
        => new()
        {
            Id = Ids.New(),
            PaymentId = paymentId,
            OrderId = orderId,
            AmountToman = amountToman,
            Reason = reason,
            Status = RefundStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now
        };

    public const string PickupReason = "pickup_fee";

    /// <summary>
    /// A full or partial refund an admin asked for. The caller holds the payment row lock, so
    /// <paramref name="reserved"/> (every refund that is not failed) cannot change underneath it.
    /// </summary>
    public static Result<Refund> RequestByAdmin(Payment payment, long reserved, long amountToman, bool partialSupported,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(payment);
        ArgumentOutOfRangeException.ThrowIfNegative(reserved);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amountToman);
        if (payment.Status != PaymentStatus.Succeeded || payment.OrderId is not { } orderId)
        {
            return PaymentActionErrors.NotRefundable;
        }

        var remainder = payment.AmountToman - reserved;
        if (amountToman > remainder)
        {
            return PaymentActionErrors.RefundExceeds;
        }

        if (amountToman < remainder && !partialSupported)
        {
            return PaymentActionErrors.GatewayNoPartial;
        }

        // The (payment, reason) index allows one refund per reason, so every admin refund carries its own.
        var refund = Request(payment.Id, orderId, amountToman, string.Empty, now);
        refund.Reason = $"admin:{refund.Id:N}";
        return refund;
    }

    /// <summary>floor((gross total - refunded) x rate), never below zero.</summary>
    public static long CommissionAfter(long grossTotal, long refunded, decimal ratePercent)
        => FinanceCommission.Amount(Math.Max(0, grossTotal - refunded), ratePercent);

    public static long ReservableAmount(long paid, long reserved, long requested, bool pickup)
    {
        if (reserved < 0 || paid <= reserved || requested <= 0 || requested > paid)
        {
            return 0;
        }

        if (pickup)
        {
            return reserved == 0 ? requested : 0;
        }

        return requested == paid ? paid - reserved : 0;
    }

    public void RequireManual(DateTimeOffset now)
    {
        if (Status == RefundStatus.Pending)
        {
            Status = RefundStatus.ManualRequired;
            UpdatedAt = now;
        }
    }

    public static bool IsValidBankReference(string? reference)
        => reference is { Length: >= 4 and <= 64 } && !string.IsNullOrWhiteSpace(reference)
            && !reference.Any(char.IsControl);

    public Result Complete(string bankReference, Guid? adminUserId, DateTimeOffset now)
    {
        if (Status is not (RefundStatus.Pending or RefundStatus.ManualRequired))
        {
            return PaymentErrors.RefundStateConflict;
        }

        if (!IsValidBankReference(bankReference))
        {
            return CommonErrors.Validation(new Dictionary<string, string[]> { ["bankReference"] = ["The bank reference must contain 4 to 64 valid characters."] });
        }

        Status = RefundStatus.Succeeded;
        BankReference = bankReference;
        CompletedByAdminUserId = adminUserId;
        UpdatedAt = now;
        Raise(new PaymentRefunded(Ids.New(), now, PaymentId, OrderId, AmountToman));
        return Result.Success();
    }

    public void MarkFailed(string reason, DateTimeOffset now)
    {
        if (Status is RefundStatus.Pending or RefundStatus.ManualRequired)
        {
            Status = RefundStatus.Failed;
            FailureReason = reason;
            UpdatedAt = now;
        }
    }
}

// TDD skeleton (E8)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Domain.Refunds;

public enum RefundStatus { Pending, ManualRequired, Succeeded, Failed }

public sealed class Refund : AggregateRoot<Guid>
{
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
        => throw new NotImplementedException();

    public void RequireManual(DateTimeOffset now) => throw new NotImplementedException();

    public Result Complete(string bankReference, Guid? adminUserId, DateTimeOffset now) => throw new NotImplementedException();

    public void MarkFailed(string reason, DateTimeOffset now) => throw new NotImplementedException();
}

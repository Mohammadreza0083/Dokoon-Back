using Dokoon.Modules.Payments.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Domain.Payments;

/// <summary>What an admin asked for. Two requests with the same key must describe the same command.</summary>
public sealed record AdminPaymentCommand(string Kind, Guid TargetId, long? Amount = null, string? Payer = null,
    string? ReasonCode = null, string? TicketId = null, string? Reason = null);

/// <summary>
/// The durable record of one admin payment action: idempotency receipt and audit detail in one row,
/// committed with the money change it describes. It never holds the confirmation password.
/// </summary>
public sealed class AdminPaymentAction : AggregateRoot<Guid>
{
    public const string Inquiry = "INQUIRY";
    public const string PaymentRefund = "PAYMENT_REFUND";
    public const string OrderRefund = "ORDER_REFUND";

    private AdminPaymentAction()
    {
    }

    public Guid ActorUserId { get; private set; }
    public Guid RequestKey { get; private set; }
    public string Kind { get; private set; } = string.Empty;
    public Guid TargetId { get; private set; }
    public Guid PaymentId { get; private set; }
    public Guid? RefundId { get; private set; }
    public long? Amount { get; private set; }
    public long? RemainderBefore { get; private set; }
    public string? Payer { get; private set; }
    public string? ReasonCode { get; private set; }
    public string? TicketId { get; private set; }
    public string? Reason { get; private set; }
    public string? IpAddress { get; private set; }
    public DateTimeOffset At { get; private set; }
    public string ResponseJson { get; private set; } = string.Empty;

    public static AdminPaymentAction Record(Guid actorUserId, Guid requestKey, AdminPaymentCommand command, Guid paymentId,
        Guid? refundId, long? remainderBefore, string? ipAddress, string responseJson, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(command);
        var action = new AdminPaymentAction
        {
            Id = Ids.New(),
            ActorUserId = actorUserId,
            RequestKey = requestKey,
            Kind = command.Kind,
            TargetId = command.TargetId,
            PaymentId = paymentId,
            RefundId = refundId,
            Amount = command.Amount,
            RemainderBefore = remainderBefore,
            Payer = command.Payer,
            ReasonCode = command.ReasonCode,
            TicketId = command.TicketId,
            Reason = command.Reason,
            IpAddress = ipAddress,
            At = now,
            ResponseJson = responseJson,
        };
        action.Raise(new AdminPaymentActionRecorded(Ids.New(), now, actorUserId,
            command.Kind == Inquiry ? "payments.inquiry.requested" : "payments.refund.requested", paymentId));
        return action;
    }

    public bool Matches(AdminPaymentCommand command)
        => command == new AdminPaymentCommand(Kind, TargetId, Amount, Payer, ReasonCode, TicketId, Reason);
}

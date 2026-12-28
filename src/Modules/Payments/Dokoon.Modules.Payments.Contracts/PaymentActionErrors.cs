using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Contracts;

public static class PaymentActionErrors
{
    public static readonly Error ForbiddenCity = new("FORBIDDEN_CITY", "The payment is outside your city.", ErrorKind.Forbidden);
    public static readonly Error NotInquirable = new("NOT_INQUIRABLE", "This payment does not need a gateway inquiry.", ErrorKind.Conflict);
    public static readonly Error NotRefundable = new("NOT_REFUNDABLE", "This payment cannot be refunded here.", ErrorKind.Conflict);
    public static readonly Error OrderNotCanceled = new("ORDER_NOT_CANCELED", "The order must finish or be canceled before a full refund.", ErrorKind.Conflict);
    public static readonly Error RefundExceeds = new("REFUND_EXCEEDS", "The amount is above the refundable remainder.", ErrorKind.Conflict);
    public static readonly Error GatewayNoPartial = new("GATEWAY_NO_PARTIAL", "The gateway does not support partial refunds.", ErrorKind.Conflict);
    public static readonly Error KeyReused = new("IDEMPOTENCY_KEY_REUSED", "This Idempotency-Key was already used for a different request.", ErrorKind.Conflict);
}

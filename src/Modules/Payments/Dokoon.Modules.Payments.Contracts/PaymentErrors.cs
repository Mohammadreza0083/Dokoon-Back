// TDD skeleton (E8)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Contracts;

public static class PaymentErrors
{
    public static readonly Error PaymentUnavailable = new("PAYMENT_UNAVAILABLE", "Online payment is temporarily unavailable.", ErrorKind.ServiceUnavailable);
    public static readonly Error GatewayNotConfigured = new("GATEWAY_NOT_CONFIGURED", "The gateway is missing merchant configuration.", ErrorKind.Validation);
    public static readonly Error GatewayExists = new("GATEWAY_EXISTS", "The gateway already exists.", ErrorKind.Conflict);
    public static readonly Error GatewayKindUnknown = new("GATEWAY_KIND_UNKNOWN", "The gateway kind is unknown.", ErrorKind.Validation);
    public static readonly Error GatewayEnabled = new("GATEWAY_ENABLED", "Disable the gateway before deleting it.", ErrorKind.Conflict);
    public static readonly Error GatewayError = new("GATEWAY_ERROR", "The gateway could not complete the request.", ErrorKind.Unexpected);
    public static readonly Error PaymentAttemptsExceeded = new("PAYMENT_ATTEMPTS_EXCEEDED", "The payment attempt limit has been reached.", ErrorKind.Conflict);
    public static readonly Error RefundStateConflict = new("REFUND_STATE_CONFLICT", "The refund cannot be completed in its current state.", ErrorKind.Conflict);
}

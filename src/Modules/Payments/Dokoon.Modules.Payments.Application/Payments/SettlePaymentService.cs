using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Application.Payments;

/// <summary>Verifies one payment attempt under a row lock; shared by the callback and the expirer.</summary>
public interface ISettlePayment
{
    Task SettleAsync(Guid paymentId, CancellationToken ct);
}

/// <summary>
/// Locks the attempt, asks the gateway to verify it and applies the outcome to the aggregate.
/// A terminal attempt is a no-op (a duplicate callback verifies nothing), a network failure leaves
/// the attempt untouched for the expirer, and a successful callback whose verify disagrees with the
/// amount fails the attempt and raises an alert.
/// </summary>
public sealed class SettlePaymentService(IPaymentSettlementStore store, IPaymentGatewayRegistry gateways,
    IPaymentAlerts alerts, TimeProvider clock) : ISettlePayment
{
    public Task SettleAsync(Guid paymentId, CancellationToken ct)
        => store.ExecuteLockedAsync(paymentId, async (payment, token) =>
        {
            if (payment is not { Status: PaymentStatus.Initiated, ProviderRef: { } providerRef })
            {
                return;
            }

            var gateway = gateways.Find(payment.Kind);
            if (gateway is null)
            {
                return;
            }

            var verified = await gateway.VerifyAsync(
                new GatewayVerifyRequest(providerRef, payment.AmountToman * 10), token);
            if (verified.IsFailure)
            {
                return;
            }

            if (payment.Succeed(verified.Value, clock.GetUtcNow()).IsFailure)
            {
                alerts.Raise("verify_mismatch", payment.Id);
            }
        }, ct);
}

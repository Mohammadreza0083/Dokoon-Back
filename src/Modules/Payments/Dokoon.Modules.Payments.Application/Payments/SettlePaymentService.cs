using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Application.Payments;

/// <summary>Verifies one payment attempt under a row lock; shared by the callback and the expirer.</summary>
public interface ISettlePayment
{
    Task SettleAsync(Guid paymentId, CancellationToken ct);
    Task SettleAfterUnsuccessfulCallbackAsync(Guid paymentId, CancellationToken ct);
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
        => SettleAsync(paymentId, inquireFirst: false, ct);

    public Task SettleAfterUnsuccessfulCallbackAsync(Guid paymentId, CancellationToken ct)
        => SettleAsync(paymentId, inquireFirst: true, ct);

    private Task SettleAsync(Guid paymentId, bool inquireFirst, CancellationToken ct)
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

            var request = new GatewayVerifyRequest(providerRef, payment.AmountToman * 10);
            if (inquireFirst)
            {
                var inquiry = await gateway.InquireAsync(request.ProviderRef, request.AmountRial, token);
                if (inquiry.IsFailure)
                {
                    return;
                }

                switch (inquiry.Value.State)
                {
                    case GatewayPaymentState.Failed:
                    case GatewayPaymentState.Reversed:
                        payment.Fail("canceled_by_user", clock.GetUtcNow());
                        return;
                    case GatewayPaymentState.PaidUnverified:
                    case GatewayPaymentState.Verified:
                        break;
                    default:
                        return;
                }
            }

            var verified = await gateway.VerifyAsync(request, token);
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

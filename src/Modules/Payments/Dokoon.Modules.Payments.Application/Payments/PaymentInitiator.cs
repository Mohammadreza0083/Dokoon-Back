using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Application.Gateways;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Application.Payments;

/// <summary>
/// Starts one payment attempt for an order, walking the enabled and configured gateways by
/// priority. A gateway that fails to start leaves a failed attempt row and the next one is tried;
/// when all fail the order stays payable and the client may retry.
/// </summary>
public sealed class PaymentInitiator(
    IGatewaySettingsStore settings,
    IPaymentGatewayRegistry gateways,
    IPaymentStore store,
    IPaymentAlerts alerts,
    IPaymentSettings paymentSettings,
    TimeProvider clock) : IPaymentInitiator, IDebtPaymentInitiator
{
    public Task<Result<PaymentStarted>> StartAsync(PaymentStartRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (paymentSettings.CallbackBaseUrl is not { Length: > 0 } callbackBase
            || string.IsNullOrEmpty(paymentSettings.ReturnUrl)
            || request.AmountToman is <= 0 or > long.MaxValue / 10)
        {
            return Task.FromResult<Result<PaymentStarted>>(PaymentErrors.PaymentUnavailable);
        }

        return store.ExecuteForOrderAsync(request.OrderId, token => StartLockedAsync(request, callbackBase, token), ct);
    }

    public Task<Result<PaymentStarted>> StartAsync(DebtPaymentStartRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (paymentSettings.CallbackBaseUrl is not { Length: > 0 } callbackBase
            || paymentSettings.DebtReturnUrl(request.ReturnApp) is null
            || request.AmountToman is <= 0 or > long.MaxValue / 10)
        {
            return Task.FromResult<Result<PaymentStarted>>(PaymentErrors.PaymentUnavailable);
        }

        return store.ExecuteForRestaurantAsync(request.RestaurantId, async token =>
        {
            var now = clock.GetUtcNow();
            var remaining = paymentSettings.MaxDebtAttempts - await store.CountDebtAttemptsAsync(
                request.RestaurantId, now.AddMinutes(-paymentSettings.DebtAttemptWindowMinutes), token);
            var expiresAt = now.AddMinutes(paymentSettings.DebtPendingTtlMinutes);
            return await StartLockedAsync(request.RestaurantId, request.AmountToman, expiresAt, null, callbackBase,
                remaining, (kind, created) => Payment.InitiateDebt(request.RestaurantId, request.ManagerUserId,
                    request.AmountToman, kind, request.ReturnApp, expiresAt, created), token);
        }, ct);
    }

    private async Task<Result<PaymentStarted>> StartLockedAsync(PaymentStartRequest request, string callbackBase,
        CancellationToken ct)
    {
        var remaining = paymentSettings.MaxAttemptsPerOrder - await store.CountAttemptsAsync(request.OrderId, ct);
        return await StartLockedAsync(request.OrderId, request.AmountToman, request.ExpiresAt, request.CustomerPhone,
            callbackBase, remaining, (kind, now) => Payment.Initiate(request.OrderId, request.CustomerUserId,
                request.AmountToman, kind, request.ExpiresAt, now), ct);
    }

    private async Task<Result<PaymentStarted>> StartLockedAsync(Guid subjectId, long amountToman, DateTimeOffset expiresAt,
        string? customerPhone, string callbackBase, int remaining, Func<string, DateTimeOffset, Payment> create,
        CancellationToken ct)
    {
        if (remaining <= 0)
        {
            return PaymentErrors.PaymentAttemptsExceeded;
        }
        foreach (var setting in (await settings.ListAsync(ct)).Where(row => row.Enabled))
        {
            var gateway = gateways.Find(setting.Kind);
            if (gateway is null || !gateway.IsConfigured)
            {
                continue;
            }

            var now = clock.GetUtcNow();
            if (expiresAt <= now)
            {
                return PaymentErrors.PaymentUnavailable;
            }

            var payment = create(gateway.Kind, now);
            var callbackUrl = new Uri($"{callbackBase.TrimEnd('/')}/v1/payments/callback/{gateway.Kind}");
            var started = await gateway.StartAsync(
                new GatewayStartRequest(payment.Id, amountToman * 10, callbackUrl, customerPhone), ct);
            if (started.IsSuccess)
            {
                payment.Attach(started.Value.ProviderRef);
                store.Add(payment);
                return new PaymentStarted(payment.Id, gateway.Kind, started.Value.RedirectUrl.ToString(),
                    payment.ExpiresAt);
            }

            payment.Fail("start_failed", clock.GetUtcNow());
            store.Add(payment);
            if (--remaining == 0)
            {
                break;
            }
        }

        alerts.Raise("start_failed_all", subjectId);
        return PaymentErrors.PaymentUnavailable;
    }
}

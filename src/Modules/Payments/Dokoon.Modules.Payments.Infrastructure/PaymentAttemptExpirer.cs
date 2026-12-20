using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Application.Payments;
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Payments.Infrastructure;

/// <summary>
/// Sweeps abandoned attempts: a payment that never got its callback is asked about at the gateway
/// two minutes after it expires. A paid-but-unverified answer is verified, a verified one is
/// accepted with a confirmed amount, and a failed or reversed one expires. Inconclusive inquiries
/// are retried each round for at most a day, then the attempt expires with an alert.
/// </summary>
public sealed partial class PaymentAttemptExpirer(
    IServiceScopeFactory scopes, TimeProvider clock, ILogger<PaymentAttemptExpirer> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan Grace = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan InquiryRetryWindow = TimeSpan.FromHours(24);

    public async Task RunOnceAsync(CancellationToken ct)
    {
        var threshold = clock.GetUtcNow() - Grace;
        Guid[] due;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
            due = await db.Payments.AsNoTracking()
                .Where(payment => payment.Status == PaymentStatus.Initiated && payment.ExpiresAt < threshold)
                .OrderBy(payment => payment.ExpiresAt)
                .Select(payment => payment.Id)
                .ToArrayAsync(ct);
        }

        foreach (var paymentId in due)
        {
            await SweepAsync(paymentId, ct);
        }
    }

    private async Task SweepAsync(Guid paymentId, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var store = services.GetRequiredService<IPaymentSettlementStore>();
        var gateways = services.GetRequiredService<IPaymentGatewayRegistry>();
        var settle = services.GetRequiredService<ISettlePayment>();
        var alerts = services.GetRequiredService<IPaymentAlerts>();
        var now = clock.GetUtcNow();
        await store.ExecuteLockedAsync(paymentId, async (payment, token) =>
        {
            if (payment is not { Status: PaymentStatus.Initiated, ProviderRef: { } providerRef }
                || payment.ExpiresAt + Grace >= now)
            {
                return;
            }

            var gateway = gateways.Find(payment.Kind);
            if (gateway is null)
            {
                return;
            }

            var inquiry = await gateway.InquireAsync(providerRef, payment.AmountToman * 10, token);
            var state = inquiry.IsSuccess ? inquiry.Value.State : GatewayPaymentState.Unknown;
            switch (state)
            {
                case GatewayPaymentState.PaidUnverified:
                case GatewayPaymentState.Verified when !gateway.InquiryConfirmsAmount:
                    await settle.SettleAsync(payment.Id, token);
                    break;
                case GatewayPaymentState.Verified:
                    if (payment.Succeed(new GatewayVerification(true, inquiry.Value.AmountRial, null, null),
                            clock.GetUtcNow()).IsFailure)
                    {
                        alerts.Raise("verify_mismatch", payment.Id);
                    }
                    break;
                case GatewayPaymentState.Failed:
                case GatewayPaymentState.Reversed:
                    payment.Expire(clock.GetUtcNow());
                    break;
                default:
                    if (now >= payment.ExpiresAt + InquiryRetryWindow)
                    {
                        payment.Expire(now);
                        alerts.Raise("inquiry_exhausted", payment.Id);
                    }
                    break;
            }
        }, ct);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);
        do
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                LogFailed(logger, error.GetType().Name);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Payment attempt sweep failed ({ErrorType})")]
    private static partial void LogFailed(ILogger logger, string errorType);
}

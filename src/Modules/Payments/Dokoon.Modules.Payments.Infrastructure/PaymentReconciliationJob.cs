using Dokoon.Modules.Payments.Application.Refunds;
using Hangfire;
using Mediator;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Modules.Payments.Infrastructure;

public sealed class PaymentReconciliationJob(ISender sender)
{
    internal const string Queue = "payments";

    [AutomaticRetry(Attempts = 3)]
    public async Task RunAsync(DateOnly day, CancellationToken ct)
    {
        var result = await sender.Send(new ReconcileCommand(day), ct);
        if (result.IsFailure)
        {
            throw new InvalidOperationException("The payment reconciliation command failed.");
        }
    }
}

public static class PaymentReconciliationRegistration
{
    public static void AddPaymentReconciliation(this IServiceCollection services)
    {
        services.AddScoped<PaymentReconciliationJob>();
        services.AddHangfireServer(options =>
        {
            options.Queues = [PaymentReconciliationJob.Queue];
            options.WorkerCount = 1;
            // Matches the OTP server: the default 15s poll makes every host shutdown wait for it.
            options.SchedulePollingInterval = TimeSpan.FromSeconds(1);
        });
        services.AddHostedService<PaymentReconciler>();
    }
}

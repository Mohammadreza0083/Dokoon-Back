using Dokoon.BuildingBlocks.Application;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Application.Payments;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Domain.Refunds;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Payments.Application.Refunds;

public sealed record ReconcileCommand(DateOnly Day) : ICommand<Result<ReconciliationReport>>, INonTransactionalCommand;

public sealed class ReconcileCommandValidator : AbstractValidator<ReconcileCommand>
{
    public ReconcileCommandValidator()
    {
        RuleFor(command => command.Day).GreaterThan(DateOnly.MinValue).LessThan(DateOnly.MaxValue);
    }
}

public interface IReconciliationStore
{
    Task<ReconciliationReport> RunOnceAsync(DateOnly day, Func<CancellationToken, Task<ReconciliationReport>> reconcile,
        CancellationToken ct);
    Task<IReadOnlyList<Payment>> ListAsync(DateOnly day, CancellationToken ct);
    Task<bool> IsSucceededAsync(Guid paymentId, CancellationToken ct);
    Task<bool> TryAddRefundAsync(Refund refund, CancellationToken ct);
}

public sealed class ReconcileCommandHandler(IReconciliationStore store, IOrderPaymentView orders, ISettlePayment settle,
    IPaymentGatewayRegistry gateways, IPaymentAlerts alerts, TimeProvider clock)
    : ICommandHandler<ReconcileCommand, Result<ReconciliationReport>>
{
    public async ValueTask<Result<ReconciliationReport>> Handle(ReconcileCommand request, CancellationToken cancellationToken)
    {
        var mismatches = new List<Guid>();
        var report = await store.RunOnceAsync(request.Day, ct => ReconcileAsync(request.Day, mismatches, ct), cancellationToken);
        foreach (var paymentId in mismatches)
        {
            alerts.Raise("gateway_mismatch", paymentId);
        }

        return report;
    }

    private async Task<ReconciliationReport> ReconcileAsync(DateOnly day, List<Guid> mismatches, CancellationToken ct)
    {
        var payments = await store.ListAsync(day, ct);
        var orderIds = payments.Select(payment => payment.OrderId).OfType<Guid>().Distinct().ToArray();
        var failedOrders = (await orders.GetAsync(orderIds, ct))
            .Where(order => order.Status is "EXPIRED" or "REJECTED" or "CANCELED_BY_CUSTOMER" or "PAYMENT_FAILED")
            .Select(order => order.OrderId).ToHashSet();
        var recovered = 0;
        var refunds = 0;

        foreach (var payment in payments)
        {
            var state = await InquireAsync(payment, ct);

            if (payment.Status == PaymentStatus.Initiated)
            {
                if (state is not (GatewayPaymentState.PaidUnverified or GatewayPaymentState.Verified))
                {
                    continue;
                }

                await settle.SettleAsync(payment.Id, ct);
                if (!await store.IsSucceededAsync(payment.Id, ct))
                {
                    continue;
                }

                recovered++;
            }

            if (payment.OrderId is { } orderId && failedOrders.Contains(orderId)
                && await store.TryAddRefundAsync(
                    Refund.Request(payment.Id, orderId, payment.AmountToman, "orphan", clock.GetUtcNow()), ct))
            {
                refunds++;
            }

            if (state is GatewayPaymentState.Reversed or GatewayPaymentState.Failed)
            {
                mismatches.Add(payment.Id);
            }
        }

        return new ReconciliationReport(day, payments.Count, recovered, refunds, mismatches.Count);
    }

    private async Task<GatewayPaymentState> InquireAsync(Payment payment, CancellationToken ct)
    {
        if (payment.ProviderRef is not { } providerRef || gateways.Find(payment.Kind) is not { } gateway)
        {
            return GatewayPaymentState.Unknown;
        }

        var inquiry = await gateway.InquireAsync(providerRef, payment.AmountToman * 10, ct);
        return inquiry.IsSuccess ? inquiry.Value.State : GatewayPaymentState.Unknown;
    }
}

public sealed record ReconciliationReport(DateOnly Day, int Checked, int Recovered, int RefundsCreated, int Mismatches);

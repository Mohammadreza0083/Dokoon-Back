using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.Modules.Ordering.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Dokoon.Modules.Dispatch.Infrastructure;

/// <summary>
/// Opens a delivery job when the restaurant marks a Dokoon-delivery order ready (owner decision:
/// the offer starts at ready, not at accept), mirrors every later status, and cancels the job with
/// its offers when the order is rejected, canceled or expired.
/// </summary>
public sealed partial class OrderEventConsumers(
    IDeliveryJobStore jobs,
    IOrderDispatchInfo orders,
    ICourierEarningPolicy earnings,
    OfferWaves waves,
    ICourierNotifier notifier,
    TimeProvider clock,
    ILogger<OrderEventConsumers> logger) :
    IIntegrationEventConsumer<OrderStatusChanged>,
    IIntegrationEventConsumer<OrderCanceled>,
    IIntegrationEventConsumer<OrderExpired>
{
    private const string Delivery = "delivery";
    private const string CourierDokoon = "dokoon";
    private const string Ready = "READY";
    private const string Rejected = "REJECTED";

    public async Task HandleAsync(OrderStatusChanged integrationEvent, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var job = await jobs.GetAsync(integrationEvent.OrderId, ct);
        if (job is null)
        {
            if (integrationEvent.Status != Ready)
            {
                return;
            }

            var order = await orders.GetAsync(integrationEvent.OrderId, ct);
            if (order is null || order.Fulfillment != Delivery || order.CourierMode != CourierDokoon)
            {
                return;
            }

            job = DeliveryJob.Open(order.OrderId, order.CashOrder, order.DueToman, earnings.EarnFor(order), now);
            job.MirrorOrderStatus(integrationEvent.Status);
            jobs.Add(job);
            var created = await waves.PlanAsync(job, order, ct);
            try
            {
                await jobs.SaveAsync(ct);
            }
            catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Another instance opened the job for the same order first; the next delivery mirrors.
                LogDuplicate(integrationEvent.OrderId);
                return;
            }

            foreach (var (courierUserId, offer) in created)
            {
                await notifier.OfferCreatedAsync(courierUserId, offer, ct);
            }

            return;
        }

        job.MirrorOrderStatus(integrationEvent.Status);
        if (integrationEvent.Status == Rejected)
        {
            await CancelAsync(job, now, ct);
            return;
        }

        await jobs.SaveAsync(ct);
    }

    public Task HandleAsync(OrderCanceled integrationEvent, CancellationToken ct) => CancelOrderAsync(integrationEvent.OrderId, ct);

    public Task HandleAsync(OrderExpired integrationEvent, CancellationToken ct) => CancelOrderAsync(integrationEvent.OrderId, ct);

    private async Task CancelOrderAsync(Guid orderId, CancellationToken ct)
    {
        var job = await jobs.GetAsync(orderId, ct);
        if (job is null)
        {
            return;
        }

        await CancelAsync(job, clock.GetUtcNow(), ct);
    }

    private async Task CancelAsync(DeliveryJob job, DateTimeOffset now, CancellationToken ct)
    {
        if (job.Status is JobStatus.Canceled or JobStatus.Delivered)
        {
            return;
        }

        var pending = job.Offers.Where(offer => offer.Status == OfferStatus.Pending)
            .Select(offer => (offer.CourierUserId, offer.Id)).ToArray();
        job.Cancel(now);
        await jobs.SaveAsync(ct);
        foreach (var (courierUserId, offerId) in pending)
        {
            await notifier.OfferRevokedAsync(courierUserId, offerId, "cancelled", ct);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Delivery job for order {OrderId} was opened by another instance")]
    private partial void LogDuplicate(Guid orderId);
}

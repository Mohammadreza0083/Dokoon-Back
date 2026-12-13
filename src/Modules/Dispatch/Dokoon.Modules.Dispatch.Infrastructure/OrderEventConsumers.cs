using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Application.Active;
using Dokoon.Modules.Dispatch.Application.Presence;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.Modules.Dispatch.Infrastructure.Persistence;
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
    DeliveryJobStore jobs,
    DispatchDbContext db,
    ICourierPresenceStore presence,
    IOrderDispatchInfo orders,
    ICourierEarningPolicy earnings,
    OfferWaves waves,
    ICourierNotifier notifier,
    TimeProvider clock,
    ILogger<OrderEventConsumers> logger) :
    IIntegrationEventConsumer<OrderStatusChanged>,
    IIntegrationEventConsumer<OrderCanceled>,
    IIntegrationEventConsumer<OrderExpired>,
    IIntegrationEventConsumer<DeliveryStageChanged>
{
    private const string Delivery = "delivery";
    private const string CourierDokoon = "dokoon";
    private const string Ready = "READY";
    private const string Rejected = "REJECTED";

    public async Task HandleAsync(OrderStatusChanged integrationEvent, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var job = await jobs.LockByOrderIdAsync(integrationEvent.OrderId, ct);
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
                await transaction.CommitAsync(ct);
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

        if (integrationEvent.Status == Rejected && job.Status is not (JobStatus.Canceled or JobStatus.Delivered))
        {
            var pending = await CancelAsync(job, now, ct);
            await transaction.CommitAsync(ct);
            await NotifyCancellationAsync(job, pending, ct);
            return;
        }

        var statusChanged = job.OrderStatus != integrationEvent.Status;
        job.MirrorOrderStatus(integrationEvent.Status);
        await jobs.SaveAsync(ct);
        await transaction.CommitAsync(ct);
        if (statusChanged && job.Status == JobStatus.Assigned)
        {
            await PublishActiveAsync(job.OrderId, job.CourierUserId!.Value, ct);
        }
    }

    public Task HandleAsync(OrderCanceled integrationEvent, CancellationToken ct) => CancelOrderAsync(integrationEvent.OrderId, ct);

    public Task HandleAsync(OrderExpired integrationEvent, CancellationToken ct) => CancelOrderAsync(integrationEvent.OrderId, ct);

    private async Task CancelOrderAsync(Guid orderId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var job = await jobs.LockByOrderIdAsync(orderId, ct);
        if (job is null || job.Status is JobStatus.Canceled or JobStatus.Delivered)
        {
            return;
        }

        var pending = await CancelAsync(job, clock.GetUtcNow(), ct);
        await transaction.CommitAsync(ct);
        await NotifyCancellationAsync(job, pending, ct);
    }

    private async Task<DeliveryOffer[]> CancelAsync(DeliveryJob job, DateTimeOffset now, CancellationToken ct)
    {
        var pending = job.Offers.Where(offer => offer.Status == OfferStatus.Pending).ToArray();
        if (job.Status == JobStatus.Assigned && job.CourierUserId is { } courierId)
        {
            await presence.FreeJobAsync(courierId, job.Id, ct);
        }

        job.Cancel(now);
        await jobs.SaveAsync(ct);
        return pending;
    }

    private async Task NotifyCancellationAsync(DeliveryJob job, DeliveryOffer[] pending, CancellationToken ct)
    {
        foreach (var offer in pending)
        {
            await notifier.OfferRevokedAsync(offer.CourierUserId, offer.Id, "cancelled", ct);
        }

        if (job.CourierUserId is { } courierId)
        {
            await notifier.ActiveOrderChangedAsync(courierId, "order.cancelled", new { orderId = job.OrderId }, ct);
        }
    }

    public Task HandleAsync(DeliveryStageChanged integrationEvent, CancellationToken ct)
        => PublishActiveAsync(integrationEvent.OrderId, integrationEvent.CourierUserId, ct);

    private async Task PublishActiveAsync(Guid orderId, Guid courierId, CancellationToken ct)
    {
        var fresh = await jobs.ReadAssignedForCourierAsync(orderId, courierId, ct);
        if (fresh is not null && await orders.GetAsync(orderId, ct) is { } order)
        {
            await notifier.ActiveOrderChangedAsync(courierId, "order.updated", fresh.ToActiveOrder(order), ct);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Delivery job for order {OrderId} was opened by another instance")]
    private partial void LogDuplicate(Guid orderId);
}

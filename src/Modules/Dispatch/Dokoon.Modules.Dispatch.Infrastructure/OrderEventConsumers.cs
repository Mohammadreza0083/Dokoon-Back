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

/// <summary>Schedules Dokoon deliveries from preparation and mirrors the order lifecycle.</summary>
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
    IIntegrationEventConsumer<OrderCourierRequested>,
    IIntegrationEventConsumer<OrderCanceled>,
    IIntegrationEventConsumer<OrderExpired>,
    IIntegrationEventConsumer<DeliveryStageChanged>
{
    private const string Rejected = "REJECTED";

    public async Task HandleAsync(OrderCourierRequested integrationEvent, CancellationToken ct)
    {
        var order = await orders.GetAsync(integrationEvent.OrderId, ct);
        if (order is not null && OfferWaves.IsEligible(order))
        {
            await HandleStatusAsync(order.OrderId, order.Status, ct, rescueOnly: true);
        }
    }

    public Task HandleAsync(OrderStatusChanged integrationEvent, CancellationToken ct)
        => HandleStatusAsync(integrationEvent.OrderId, integrationEvent.Status, ct);

    private async Task HandleStatusAsync(Guid orderId, string eventStatus, CancellationToken ct, bool rescueOnly = false)
    {
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var job = await jobs.LockByOrderIdAsync(orderId, ct);
        if (rescueOnly && job is not null)
        {
            return;
        }

        if (eventStatus == Rejected && job is { Status: not (JobStatus.Canceled or JobStatus.Delivered) })
        {
            var pending = await CancelAsync(job, now, ct);
            await transaction.CommitAsync(ct);
            await NotifyCancellationAsync(job, pending, ct);
            return;
        }

        var order = eventStatus is "ACCEPTED" or "PREPARING" or "READY"
            ? await orders.GetAsync(orderId, ct) : null;
        if (job is null)
        {
            if (order is null || !OfferWaves.IsEligible(order))
            {
                return;
            }

            job = DeliveryJob.Open(order.OrderId, order.CashOrder, order.DueToman, earnings.EarnFor(order), now, order.CourierCommissionRate is null && order.CourierRescueDiff == 0 ? null : order.DeliveryFeeToman + order.CourierRescueDiff);
            jobs.Add(job);
        }

        string status = order?.Status ?? eventStatus;
        bool statusChanged = job.OrderStatus != status;
        job.MirrorOrderStatus(status);
        var created = order is not null && job.Status == JobStatus.Offering
            ? await waves.PlanAsync(job, order, ct) : [];
        try
        {
            await jobs.SaveAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            LogDuplicate(orderId);
            return;
        }

        foreach (var (courierUserId, offer) in created)
        {
            await notifier.OfferCreatedAsync(courierUserId, offer, ct);
        }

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

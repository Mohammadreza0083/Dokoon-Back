using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Ordering.Infrastructure;

/// <summary>
/// Applies the dispatch events to the order, which owns the status. Delivery is at least once and a
/// canceled order is an expected case: a failed domain call is only logged with the order id, never
/// thrown, so one stale event cannot block the dispatch outbox.
/// </summary>
public sealed partial class DispatchEventConsumers(OrderingDbContext db, OrderRealtimePublisher realtime, TimeProvider clock,
    ILogger<DispatchEventConsumers> logger) :
    IIntegrationEventConsumer<CourierAssigned>,
    IIntegrationEventConsumer<CourierReleased>,
    IIntegrationEventConsumer<DeliveryStageChanged>,
    IIntegrationEventConsumer<DeliveryPickedUp>,
    IIntegrationEventConsumer<DeliveryCompleted>
{
    public Task HandleAsync(CourierAssigned integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return ApplyAsync(integrationEvent.OrderId, order => order.AssignCourier(integrationEvent.CourierUserId,
            integrationEvent.CourierName, integrationEvent.CourierPhone, clock.GetUtcNow()), ct, publishRestaurantUpdate: true);
    }

    public Task HandleAsync(CourierReleased integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return ApplyAsync(integrationEvent.OrderId, order => order.ReleaseCourier(clock.GetUtcNow()),
            ct, integrationEvent.CourierUserId, publishRestaurantUpdate: true);
    }

    public Task HandleAsync(DeliveryStageChanged integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return ApplyAsync(integrationEvent.OrderId, order => order.SetCourierStage(integrationEvent.Stage, clock.GetUtcNow()),
            ct, integrationEvent.CourierUserId, publishRestaurantUpdate: true);
    }

    public Task HandleAsync(DeliveryPickedUp integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return ApplyAsync(integrationEvent.OrderId, order => order.PickUpByCourier(clock.GetUtcNow()), ct, integrationEvent.CourierUserId);
    }

    public Task HandleAsync(DeliveryCompleted integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return ApplyAsync(integrationEvent.OrderId,
            order => order.Deliver(integrationEvent.CashCollectedToman is not null, clock.GetUtcNow()), ct, integrationEvent.CourierUserId);
    }

    private async Task ApplyAsync(Guid orderId, Func<Order, Result> apply, CancellationToken ct,
        Guid? expectedCourier = null, bool publishRestaurantUpdate = false)
    {
        var order = await db.Orders.SingleOrDefaultAsync(value => value.Id == orderId, ct);
        if (order is null || (expectedCourier is { } courier && order.CourierUserId != courier))
        {
            return;
        }

        var result = apply(order);
        if (result.IsFailure)
        {
            LogIgnored(logger, orderId, result.Error.Code);
            return;
        }

        await db.SaveChangesAsync(ct);
        if (publishRestaurantUpdate)
        {
            await realtime.PublishCourierUpdateAsync(order, ct);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Dispatch event for order {OrderId} was not applied ({ErrorCode})")]
    private static partial void LogIgnored(ILogger logger, Guid orderId, string errorCode);
}

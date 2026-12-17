using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Inbox;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Promotions.Domain.Promos;
using Dokoon.Modules.Promotions.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Promotions.Infrastructure;

public sealed class ReservationReleaseConsumers(PromotionsDbContext db, InboxGuard<PromotionsDbContext> inbox)
    : IIntegrationEventConsumer<OrderCanceled>, IIntegrationEventConsumer<OrderExpired>, IIntegrationEventConsumer<OrderStatusChanged>
{
    public Task HandleAsync(OrderCanceled integrationEvent, CancellationToken ct)
        => ReleaseAsync(integrationEvent.EventId, integrationEvent.OrderId, ct);

    public Task HandleAsync(OrderExpired integrationEvent, CancellationToken ct)
        => ReleaseAsync(integrationEvent.EventId, integrationEvent.OrderId, ct);

    public Task HandleAsync(OrderStatusChanged integrationEvent, CancellationToken ct)
        => integrationEvent.Status is "REJECTED" or "PAYMENT_FAILED"
            ? ReleaseAsync(integrationEvent.EventId, integrationEvent.OrderId, ct)
            : Task.CompletedTask;

    private async Task ReleaseAsync(Guid eventId, Guid orderId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await inbox.TryMarkProcessedAsync(eventId, nameof(ReservationReleaseConsumers), ct))
        {
            await ReleaseOrdersAsync(db, [orderId], ct);
        }

        await transaction.CommitAsync(ct);
    }

    internal static Task<int> ReleaseOrdersAsync(PromotionsDbContext db, Guid[] orders, CancellationToken ct)
        => db.PromoReservations.Where(r => orders.Contains(r.OrderId) && r.Status == PromoReservation.Reserved)
            .ExecuteUpdateAsync(row => row.SetProperty(r => r.Status, PromoReservation.Released), ct);
}

using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Inbox;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Infrastructure.Persistence;

namespace Dokoon.Modules.Payments.Infrastructure;

/// <summary>Copies a committed gateway action to the admin activity log once per event.</summary>
public sealed class AdminGatewayActionAudit(PaymentsDbContext db, InboxGuard<PaymentsDbContext> inbox, IAdminAuditLog audit)
    : IIntegrationEventConsumer<AdminGatewayActionRecorded>
{
    public async Task HandleAsync(AdminGatewayActionRecorded integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (!await inbox.TryMarkProcessedAsync(integrationEvent.EventId, nameof(AdminGatewayActionAudit), ct))
        {
            return;
        }

        await audit.WriteAsync(integrationEvent.ActorUserId, integrationEvent.Action, integrationEvent.GatewayId.ToString(), ct);
        await transaction.CommitAsync(ct);
    }
}

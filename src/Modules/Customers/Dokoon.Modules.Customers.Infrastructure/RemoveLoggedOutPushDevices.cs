using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Customers.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Customers.Infrastructure;

public sealed class RemoveLoggedOutPushDevices(CustomersDbContext db) : IIntegrationEventConsumer<CustomerSessionsLoggedOut>
{
    public async Task HandleAsync(CustomerSessionsLoggedOut integrationEvent, CancellationToken ct)
    {
        await db.Devices.Where(device => device.UserId == integrationEvent.UserId && device.SessionId.HasValue
                && integrationEvent.SessionIds.Contains(device.SessionId.Value))
            .ExecuteDeleteAsync(ct);
    }
}

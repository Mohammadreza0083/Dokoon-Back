using Dokoon.Modules.Dispatch.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence;

public sealed class CourierOrderAccess(DispatchDbContext db) : ICourierOrderAccess
{
    public Task<bool> OwnsAsync(Guid orderId, Guid userId, CancellationToken ct)
        => db.DeliveryJobs.AnyAsync(x => x.OrderId == orderId && x.CourierUserId == userId, ct);
}

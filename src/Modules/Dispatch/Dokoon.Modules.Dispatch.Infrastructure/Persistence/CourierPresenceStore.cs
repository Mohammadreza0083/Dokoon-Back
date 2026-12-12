using Dokoon.Modules.Dispatch.Application.Presence;
using Dokoon.Modules.Dispatch.Domain.Presence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence;

public sealed class CourierPresenceStore(DispatchDbContext db) : ICourierPresenceStore
{
    public Task<CourierPresence?> GetAsync(Guid userId, CancellationToken ct)
        => db.CourierPresence.SingleOrDefaultAsync(row => row.Id == userId, ct);

    public void Add(CourierPresence p) => db.CourierPresence.Add(p);

    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}

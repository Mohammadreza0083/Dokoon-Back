using Dokoon.Modules.Dispatch.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence;

public sealed class DashboardCourierPresence(DispatchDbContext db) : IDashboardCourierPresence
{
    public Task<int> OnlineAmongAsync(IReadOnlyList<Guid> approved, CancellationToken ct)
        => db.CourierPresence.CountAsync(row => row.Online && approved.Contains(row.Id), ct);
}

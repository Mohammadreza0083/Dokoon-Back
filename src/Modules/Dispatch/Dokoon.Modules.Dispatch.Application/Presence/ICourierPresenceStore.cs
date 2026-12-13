// TDD skeleton (E7)
using Dokoon.Modules.Dispatch.Domain.Presence;

namespace Dokoon.Modules.Dispatch.Application.Presence;


public interface ICourierPresenceStore
{
    Task<CourierPresence?> GetAsync(Guid userId, CancellationToken ct);
    async Task FreeJobAsync(Guid userId, Guid jobId, CancellationToken ct)
    {
        var row = await GetAsync(userId, ct);
        if (row?.ActiveJobId == jobId)
        {
            row.Free();
        }
    }

    void Add(CourierPresence p);
    Task SaveAsync(CancellationToken ct);
}

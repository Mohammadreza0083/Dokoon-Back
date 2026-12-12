// TDD skeleton (E7)
using Dokoon.Modules.Dispatch.Domain.Presence;

namespace Dokoon.Modules.Dispatch.Application.Presence;


public interface ICourierPresenceStore
{
    Task<CourierPresence?> GetAsync(Guid userId, CancellationToken ct);
    void Add(CourierPresence p);
    Task SaveAsync(CancellationToken ct);
}

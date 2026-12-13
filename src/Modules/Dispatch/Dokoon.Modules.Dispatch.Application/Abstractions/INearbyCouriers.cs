// TDD skeleton (E7)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Dispatch.Application.Abstractions;


public interface INearbyCouriers
{
    Task<IReadOnlyList<Guid>> FindAsync(GeoPoint restaurant, double radiusKm, int take, Guid jobId,
        DateTimeOffset now, CancellationToken ct);
}

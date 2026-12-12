// TDD skeleton (E7)
using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Dispatch.Infrastructure;


public sealed class NearbyCouriers : INearbyCouriers
{
    public Task<IReadOnlyList<Guid>> FindAsync(GeoPoint restaurant, double radiusKm, int take, Guid jobId,
        DateTimeOffset now, CancellationToken ct) => throw new NotImplementedException();
}

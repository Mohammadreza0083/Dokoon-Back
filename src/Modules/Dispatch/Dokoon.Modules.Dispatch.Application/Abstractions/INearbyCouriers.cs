using Dokoon.SharedKernel;

namespace Dokoon.Modules.Dispatch.Application.Abstractions;

public interface INearbyCouriers
{
    Task<IReadOnlyList<Guid>> FindAsync(GeoPoint restaurant, Guid cityId, double? radiusKm, DateTimeOffset now,
        CancellationToken ct);
}

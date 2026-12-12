using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.Modules.Onboarding.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Onboarding.Infrastructure.Partners;

/// <summary>See <see cref="IFleetManagerQuery"/>: fleet membership and the contract summary.</summary>
public sealed class FleetManagerQuery(OnboardingDbContext db) : IFleetManagerQuery
{
    public Task<bool> IsManagerAsync(Guid userId, CancellationToken ct)
        => db.Fleets.AnyAsync(fleet => fleet.ManagerUserId == userId, ct);

    public async Task<FleetSummary?> FleetOfAsync(Guid userId, CancellationToken ct)
    {
        var fleet = await db.Fleets.AsNoTracking().SingleOrDefaultAsync(row => row.ManagerUserId == userId, ct);
        return fleet is null
            ? null
            : new FleetSummary(
                fleet.Id,
                fleet.Name,
                fleet.Type == FleetType.Taxi ? "taxi" : "motor_team",
                fleet.Status == FleetStatus.Active ? "active" : "suspended");
    }
}

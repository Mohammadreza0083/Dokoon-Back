using Dokoon.Modules.Onboarding.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Onboarding.Infrastructure.Persistence;

public sealed class CourierStatementBeneficiaries(OnboardingDbContext db) : ICourierStatementBeneficiaries
{
    public Task<Guid?> CourierUserIdAsync(Guid courierId, CancellationToken ct)
        => db.Couriers.AsNoTracking().Where(courier => courier.Id == courierId).Select(courier => (Guid?)courier.UserId)
            .SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyDictionary<CourierStatementBeneficiary, string>> DisplayNamesAsync(
        IReadOnlyList<CourierStatementBeneficiary> beneficiaries, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(beneficiaries);
        var courierIds = beneficiaries.Where(item => !item.IsFleet).Select(item => item.Id).ToArray();
        var fleetIds = beneficiaries.Where(item => item.IsFleet).Select(item => item.Id).ToArray();
        var names = new Dictionary<CourierStatementBeneficiary, string>();
        if (courierIds.Length > 0)
        {
            var couriers = await db.Couriers.AsNoTracking().Where(courier => courierIds.Contains(courier.UserId))
                .Select(courier => new { courier.UserId, courier.Name }).ToArrayAsync(ct);
            foreach (var courier in couriers)
            {
                names.Add(new CourierStatementBeneficiary(courier.UserId, false), courier.Name);
            }
        }

        if (fleetIds.Length > 0)
        {
            var fleets = await db.Fleets.AsNoTracking().Where(fleet => fleetIds.Contains(fleet.Id))
                .Select(fleet => new { fleet.Id, fleet.Name }).ToArrayAsync(ct);
            foreach (var fleet in fleets)
            {
                names.Add(new CourierStatementBeneficiary(fleet.Id, true), fleet.Name);
            }
        }

        return names;
    }
}

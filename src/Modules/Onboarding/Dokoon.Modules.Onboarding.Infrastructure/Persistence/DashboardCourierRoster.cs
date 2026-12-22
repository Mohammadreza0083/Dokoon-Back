using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Onboarding.Domain;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Onboarding.Infrastructure.Persistence;

public sealed class DashboardCourierRoster(OnboardingDbContext db) : IDashboardCourierRoster
{
    public async Task<IReadOnlyList<Guid>> ApprovedUserIdsAsync(CancellationToken ct)
        => await db.Couriers.Where(courier => courier.Status == CourierStatus.Approved)
            .Select(courier => courier.UserId).ToArrayAsync(ct);
}

using Dokoon.BuildingBlocks.Application.Specifications;
using Dokoon.Modules.Onboarding.Application.Admin;
using Dokoon.Modules.Onboarding.Domain;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Onboarding.Infrastructure.Persistence;

/// <summary>See <see cref="IAdminShebaRequests"/>.</summary>
public sealed class AdminShebaRequests(OnboardingDbContext db) : IAdminShebaRequests
{
    public async Task<(int Total, IReadOnlyList<ShebaRequestRow> Rows)> ListAsync(ShebaRequestsByStatus filter, int skip, int take,
        CancellationToken ct)
    {
        var source = db.ShebaChangeRequests.AsNoTracking().Apply(filter);
        var total = await source.CountAsync(ct);
        var page = await source.Skip(skip).Take(take).ToArrayAsync(ct);
        var managers = page.Where(row => row.Kind == DocumentOwner.Restaurant).Select(row => row.UserId).ToArray();
        var riders = page.Where(row => row.Kind == DocumentOwner.Courier).Select(row => row.UserId).ToArray();
        var restaurants = await db.RestaurantApplications.AsNoTracking().Where(row => managers.Contains(row.ManagerUserId))
            .Select(row => new Partner(row.ManagerUserId, row.Name, row.Sheba)).ToDictionaryAsync(row => row.UserId, ct);
        var couriers = await db.Couriers.AsNoTracking().Where(row => riders.Contains(row.UserId))
            .Select(row => new Partner(row.UserId, row.Name, row.Sheba)).ToDictionaryAsync(row => row.UserId, ct);

        return (total, page.Select(row =>
        {
            var partner = (row.Kind == DocumentOwner.Restaurant ? restaurants : couriers).GetValueOrDefault(row.UserId);
            return new ShebaRequestRow(row, partner?.Name ?? string.Empty, partner?.Sheba);
        }).ToArray());
    }

    public async Task<ShebaChangeRequest?> FindForUpdateAsync(Guid id, CancellationToken ct)
        => (await db.ShebaChangeRequests
            .FromSql($"SELECT * FROM onboarding.sheba_change_requests WHERE id = {id} FOR UPDATE").ToListAsync(ct)).SingleOrDefault();

    private sealed record Partner(Guid UserId, string Name, string? Sheba);
}

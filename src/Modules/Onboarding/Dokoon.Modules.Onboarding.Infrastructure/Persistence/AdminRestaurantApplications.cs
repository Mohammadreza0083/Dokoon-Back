using Dokoon.Modules.Onboarding.Application.Admin;
using Dokoon.Modules.Onboarding.Domain;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Onboarding.Infrastructure.Persistence;

public sealed class AdminRestaurantApplications(OnboardingDbContext db) : IAdminRestaurantApplications
{
    public async Task<(int Total, IReadOnlyList<RestaurantApplication> Rows)> ListAsync(Guid? cityId,
        RestaurantApplicationStatus status, string? search, int skip, int take, CancellationToken ct)
    {
        var rows = Scope(cityId).AsNoTracking().Where(app => app.Status == status);
        if (!string.IsNullOrEmpty(search))
        {
            var query = "%" + search.Replace("!", "!!", StringComparison.Ordinal)
                .Replace("%", "!%", StringComparison.Ordinal).Replace("_", "!_", StringComparison.Ordinal) + "%";
            rows = rows.Where(app => EF.Functions.ILike(app.Name, query, "!"));
        }

        var total = await rows.CountAsync(ct);
        var page = await rows.OrderByDescending(app => app.SubmittedAt).ThenByDescending(app => app.Id)
            .Skip(skip).Take(take).ToArrayAsync(ct);
        return (total, page);
    }

    public Task<RestaurantApplication?> FindAsync(Guid id, Guid? cityId, bool track, CancellationToken ct)
    {
        var rows = Scope(cityId);
        return (track ? rows : rows.AsNoTracking()).SingleOrDefaultAsync(app => app.Id == id, ct);
    }

    private IQueryable<RestaurantApplication> Scope(Guid? cityId)
        => db.RestaurantApplications.Where(app => cityId == null || app.CityId == cityId);
}

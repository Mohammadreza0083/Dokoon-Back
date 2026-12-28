using Dokoon.Modules.Geo.Application.Admin;
using Dokoon.Modules.Geo.Domain.Cities;
using Dokoon.Modules.Geo.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Geo.Infrastructure;

public sealed class AdminCities(GeoDbContext db) : IAdminCities
{
    public async Task<IReadOnlyList<AdminCityDto>> ListAsync(Guid? cityId, CancellationToken ct)
        => await Scope(cityId).OrderBy(city => city.SortOrder).ThenBy(city => city.Id)
            .Select(city => new AdminCityDto(city.Id, city.Name, city.IsActive)).ToArrayAsync(ct);

    public Task<City?> FindAsync(Guid id, Guid? cityId, CancellationToken ct)
        => Scope(cityId).SingleOrDefaultAsync(city => city.Id == id, ct);

    private IQueryable<City> Scope(Guid? cityId) => db.Cities.Where(city => cityId == null || city.Id == cityId);
}

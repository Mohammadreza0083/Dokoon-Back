using Dokoon.Modules.Geo.Application.Admin;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Geo.Domain.Cities;
using Dokoon.Modules.Geo.Domain.Zones;
using Dokoon.Modules.Geo.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Geo.Infrastructure;

public sealed class AdminCitySettingsStore(GeoDbContext db) : IAdminCitySettingsStore, ICitySupportPhoneReader
{
    public async Task<IReadOnlyList<City>> ListAsync(CancellationToken ct)
        => await db.Cities.AsNoTracking().OrderBy(city => city.SortOrder).ThenBy(city => city.Name).ThenBy(city => city.Id)
            .ToArrayAsync(ct);

    public async Task<City?> FindForUpdateAsync(Guid id, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM geo.cities WHERE id = {id} FOR UPDATE", ct);
        return await db.Cities.SingleOrDefaultAsync(city => city.Id == id, ct);
    }

    public async Task<bool> IsNameAvailableAsync(string name, Guid? excludeCityId, CancellationToken ct)
    {
        // Serialize creates and renames sharing a case-insensitive city name across requests.
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({31642}, hashtext(UPPER({name})))", ct);
        var escaped = name.Replace("!", "!!", StringComparison.Ordinal)
            .Replace("_", "!_", StringComparison.Ordinal).Replace("%", "!%", StringComparison.Ordinal);
        return !await db.Cities.AnyAsync(city => (excludeCityId == null || city.Id != excludeCityId)
            && EF.Functions.ILike(city.Name, escaped, "!"), ct);
    }

    public async Task ReplaceCoverageAsync(ServiceZone zone, CancellationToken ct)
    {
        var active = await db.Zones.Where(existing => existing.CityId == zone.CityId && existing.IsActive).ToArrayAsync(ct);
        foreach (var previous in active)
        {
            previous.Deactivate();
        }

        db.Zones.Add(zone);
    }

    public void Add(City city, ServiceZone zone)
    {
        db.Cities.Add(city);
        db.Zones.Add(zone);
    }

    public Task<string?> GetSupportPhoneAsync(Guid cityId, CancellationToken ct)
        => db.Cities.AsNoTracking().Where(city => city.Id == cityId && city.IsActive)
            .Select(city => city.SupportPhone).SingleOrDefaultAsync(ct);
}

using Dokoon.Modules.Geo.Application.Abstractions;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Geo.Application.GetCities;

public sealed class GetCitiesQueryHandler(IGeoReadStore store) : IQueryHandler<GetCitiesQuery, Result<IReadOnlyList<CityDto>>>
{
    public async ValueTask<Result<IReadOnlyList<CityDto>>> Handle(GetCitiesQuery query, CancellationToken cancellationToken)
    {
        var cities = await store.ListActiveCitiesAsync(cancellationToken);
        return cities.Select(c => new CityDto(c.Id.ToString(), c.Name, new LatLngDto(c.Lat, c.Lng))).ToList();
    }
}

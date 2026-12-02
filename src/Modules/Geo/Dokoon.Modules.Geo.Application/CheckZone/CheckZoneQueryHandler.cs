using Dokoon.Modules.Geo.Application.Abstractions;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Geo.Application.CheckZone;

public sealed class CheckZoneQueryHandler(IGeoReadStore store) : IQueryHandler<CheckZoneQuery, Result<ZoneCheckDto>>
{
    public async ValueTask<Result<ZoneCheckDto>> Handle(CheckZoneQuery query, CancellationToken cancellationToken)
    {
        var point = GeoPoint.Create(query.Lat, query.Lng);
        if (point.IsFailure)
        {
            return point.Error;
        }

        var city = await store.FindCityAtAsync(point.Value, cancellationToken);
        return new ZoneCheckDto(city is not null, city?.ToString());
    }
}

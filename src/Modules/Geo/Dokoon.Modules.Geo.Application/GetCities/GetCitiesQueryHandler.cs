using Dokoon.Modules.Geo.Application.Abstractions;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Geo.Application.GetCities;

#pragma warning disable CS9113 // red phase: removed with the implementation
public sealed class GetCitiesQueryHandler(IGeoReadStore store) : IQueryHandler<GetCitiesQuery, Result<IReadOnlyList<CityDto>>>
{
    public ValueTask<Result<IReadOnlyList<CityDto>>> Handle(GetCitiesQuery query, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

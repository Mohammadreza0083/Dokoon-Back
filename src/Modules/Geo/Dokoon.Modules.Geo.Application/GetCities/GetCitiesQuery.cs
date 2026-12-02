using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Geo.Application.GetCities;

public sealed record GetCitiesQuery : IQuery<Result<IReadOnlyList<CityDto>>>;

public sealed record LatLngDto(double Lat, double Lng);

public sealed record CityDto(string Id, string Name, LatLngDto Center);

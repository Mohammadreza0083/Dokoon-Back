using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Geo.Application.CheckZone;

public sealed record CheckZoneQuery(double Lat, double Lng) : IQuery<Result<ZoneCheckDto>>;

/// <param name="InZone">True when an active zone of an active city covers the point.</param>
/// <param name="CityId">That city; null when outside.</param>
public sealed record ZoneCheckDto(bool InZone, string? CityId);

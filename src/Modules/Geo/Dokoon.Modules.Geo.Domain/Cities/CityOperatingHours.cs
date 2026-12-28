namespace Dokoon.Modules.Geo.Domain.Cities;

public sealed record CityOperatingRange(string From, string To);
public sealed record CityOperatingDay(int Day, IReadOnlyList<CityOperatingRange> Ranges);
public sealed record CityOperatingHours(IReadOnlyList<CityOperatingDay> Days);

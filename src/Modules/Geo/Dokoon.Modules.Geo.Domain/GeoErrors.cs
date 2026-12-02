using Dokoon.SharedKernel;

namespace Dokoon.Modules.Geo.Domain;

public static class GeoErrors
{
    /// <summary>Used by other modules (addresses, quotes) when a location is outside every service zone.</summary>
    public static readonly Error OutOfZone = new("OUT_OF_ZONE", "This location is outside the service area.", ErrorKind.Validation);
}

using Microsoft.AspNetCore.Http;

namespace Dokoon.BuildingBlocks.Web;

/// <summary>The container probe routes. Exemptions match them exactly, never everything under /health.</summary>
public static class ProbeRoutes
{
    public const string Live = "/health/live";
    public const string Ready = "/health/ready";

    public static bool Matches(PathString path)
        => path.Equals(Live, StringComparison.OrdinalIgnoreCase) || path.Equals(Ready, StringComparison.OrdinalIgnoreCase);
}

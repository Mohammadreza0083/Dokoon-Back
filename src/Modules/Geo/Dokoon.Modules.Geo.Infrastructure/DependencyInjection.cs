using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Modules.Geo.Infrastructure;

public static class DependencyInjection
{
    public const string ModuleKey = "Geo";

    /// <summary>DbContext, unit of work (keyed "Geo"), <c>GeoReadStore</c> as both read store and IServiceAreaQuery.</summary>
    public static IServiceCollection AddGeoInfrastructure(this IServiceCollection services, IConfiguration configuration)
        => throw new NotImplementedException();
}

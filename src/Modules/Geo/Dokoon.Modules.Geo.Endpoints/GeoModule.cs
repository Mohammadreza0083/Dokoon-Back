using Dokoon.BuildingBlocks.Web;
using Dokoon.Modules.Geo.Application.Admin;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Geo.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dokoon.Modules.Geo.Endpoints;

/// <summary>Composition entry point of the Geo module.</summary>
public sealed class GeoModule : IModule
{
    /// <inheritdoc />
    public string Name => "Geo";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddGeoInfrastructure(configuration);
        services.AddScoped<IAdminCities, AdminCities>();
        services.AddScoped<AdminCitySettingsStore>();
        services.AddScoped<IAdminCitySettingsStore>(sp => sp.GetRequiredService<AdminCitySettingsStore>());
        services.AddScoped<ICitySupportPhoneReader>(sp => sp.GetRequiredService<AdminCitySettingsStore>());
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
        GeoEndpoints.Map(v1);
        AdminCityEndpoints.Map(v1);
        AdminCitySettingsEndpoints.Map(v1);
    }
}

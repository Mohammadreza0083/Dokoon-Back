using Dokoon.BuildingBlocks.Web;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dokoon.Modules.Geo.Endpoints;

/// <summary>Composition entry point of the Geo module. Not yet listed in Program.cs (step 7 of B-16).</summary>
public sealed class GeoModule : IModule
{
    /// <inheritdoc />
    public string Name => "Geo";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
    }
}

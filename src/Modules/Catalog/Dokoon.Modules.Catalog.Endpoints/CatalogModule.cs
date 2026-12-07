using Dokoon.BuildingBlocks.Web;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dokoon.Modules.Catalog.Endpoints;

/// <summary>Composition entry point of the Catalog module.</summary>
public sealed class CatalogModule : IModule
{
    /// <inheritdoc />
    public string Name => "Catalog";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
    }
}

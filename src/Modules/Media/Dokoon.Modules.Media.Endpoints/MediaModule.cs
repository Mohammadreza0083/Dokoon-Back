using Dokoon.BuildingBlocks.Web;
using Dokoon.Modules.Media.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dokoon.Modules.Media.Endpoints;

/// <summary>Composition entry point of the Media module.</summary>
public sealed class MediaModule : IModule
{
    /// <inheritdoc />
    public string Name => "Media";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
        => services.AddMediaInfrastructure(configuration);

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
        MediaEndpoints.Map(v1);
        AdminBannerImageEndpoint.Map(v1);
    }
}

using Dokoon.BuildingBlocks.Web;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dokoon.Modules.Media.Endpoints;

/// <summary>Composition entry point of the Media module. Not yet listed in Program.cs (B-18).</summary>
public sealed class MediaModule : IModule
{
    /// <inheritdoc />
    public string Name => "Media";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
    }
}

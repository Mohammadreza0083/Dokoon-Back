using Dokoon.BuildingBlocks.Web;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Modules.Sample.Endpoints;

/// <summary>Composition entry point of the Sample module.</summary>
public sealed class SampleModule : IModule
{
    /// <inheritdoc />
    public string Name => "Sample";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
    }
}

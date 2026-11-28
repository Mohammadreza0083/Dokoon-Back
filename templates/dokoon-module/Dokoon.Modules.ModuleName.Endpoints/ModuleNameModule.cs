using Dokoon.BuildingBlocks.Web;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Modules.ModuleName.Endpoints;

/// <summary>Composition entry point of the ModuleName module.</summary>
public sealed class ModuleNameModule : IModule
{
    /// <inheritdoc />
    public string Name => "ModuleName";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
    }
}

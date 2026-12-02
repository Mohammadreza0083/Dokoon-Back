using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dokoon.BuildingBlocks.Web;

/// <summary>The only thing the host knows about a module.</summary>
public interface IModule
{
    string Name { get; }

    void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment);

    /// <summary>Maps the module's routes onto the versioned group (<c>/v1</c>).</summary>
    void MapEndpoints(IEndpointRouteBuilder v1);
}

using Dokoon.BuildingBlocks.Web;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Identity.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dokoon.Modules.Identity.Endpoints;

/// <summary>Composition entry point of the Identity module.</summary>
public sealed class IdentityModule : IModule
{
    /// <inheritdoc />
    public string Name => "Identity";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddIdentityInfrastructure(configuration, environment);
        services.AddPermissionPolicies();
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
        AuthEndpoints.Map(v1);
        AdminEndpoints.Map(v1);
        AdminAccountEndpoints.Map(v1);
        AdminWebEndpoints.Map(v1);
        AdminAuditEndpoints.Map(v1);
    }
}

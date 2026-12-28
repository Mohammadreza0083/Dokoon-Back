using Dokoon.BuildingBlocks.Web;
using Dokoon.Modules.Content.Application.Admin;
using Dokoon.Modules.Content.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dokoon.Modules.Content.Endpoints;

/// <summary>Composition entry point of the Content module.</summary>
public sealed class ContentModule : IModule
{
    /// <inheritdoc />
    public string Name => "Content";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddContentInfrastructure(configuration);
        services.AddScoped<IAdminContentStore, AdminContentStore>();
        services.AddScoped<IAdminGeneralSettingsStore, AdminGeneralSettingsStore>();
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
        ContentEndpoints.Map(v1);
        AdminContentEndpoints.Map(v1);
    }
}

using Dokoon.BuildingBlocks.Web;
using Dokoon.Modules.Customers.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dokoon.Modules.Customers.Endpoints;

/// <summary>Composition entry point of the Customers module.</summary>
public sealed class CustomersModule : IModule
{
    /// <inheritdoc />
    public string Name => "Customers";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
        => services.AddCustomersInfrastructure(configuration);

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
        ProfileEndpoints.Map(v1);
        AddressEndpoints.Map(v1);
        FavoriteEndpoints.Map(v1);
        AdminCustomerEndpoints.Map(v1);
    }
}

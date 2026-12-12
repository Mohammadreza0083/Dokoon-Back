using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.BuildingBlocks.Infrastructure.Realtime;
using Dokoon.BuildingBlocks.Web;
using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Application.Presence;
using Dokoon.Modules.Dispatch.Domain;
using Dokoon.Modules.Dispatch.Infrastructure;
using Dokoon.Modules.Dispatch.Infrastructure.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Dispatch.Endpoints;

/// <summary>Composition entry point of the Dispatch module.</summary>
public sealed class DispatchModule : IModule
{
    /// <inheritdoc />
    public string Name => "Dispatch";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddDbContext<DispatchDbContext>((_, builder) => builder.UseDokoonPostgres(
            configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Database:ConnectionString is required."),
            DispatchDbContext.SchemaName,
            typeof(DispatchDbContext).Assembly));
        services.AddKeyedScoped<IUnitOfWork>(Name, (sp, _) => new EfUnitOfWork<DispatchDbContext>(sp.GetRequiredService<DispatchDbContext>()));
        services.AddOutboxDispatcher<DispatchDbContext>();

        services.AddOptions<DispatchOptions>().BindConfiguration(Name).ValidateOnStart();
        services.AddSingleton<IValidateOptions<DispatchOptions>, DispatchOptionsValidator>();
        services.AddDokoonRealtime();
        services.TryAddSingleton<IStreamTicketStore, StreamTicketStore>();
        services.AddScoped<ICourierPresenceStore, CourierPresenceStore>();
        services.AddScoped<IDeliveryJobStore, DeliveryJobStore>();
        services.AddScoped<INearbyCouriers, NearbyCouriers>();
        services.AddScoped<ICourierNotifier, CourierRealtimeNotifier>();
        services.AddScoped<ICourierEarningPolicy, DefaultEarningPolicy>();
        services.AddScoped<OrderEventConsumers>();
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
        CourierStatusEndpoints.Map(v1);
        OfferEndpoints.Map(v1);
        CourierStreamEndpoints.Map(v1);
        ActiveDeliveryEndpoints.Map(v1);
        CourierHistoryEndpoints.Map(v1);
    }
}

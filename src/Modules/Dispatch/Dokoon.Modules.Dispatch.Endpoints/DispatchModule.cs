using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.BuildingBlocks.Infrastructure.Realtime;
using Dokoon.BuildingBlocks.Web;
using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Application.Finance;
using Dokoon.Modules.Dispatch.Application.History;
using Dokoon.Modules.Dispatch.Application.Presence;
using Dokoon.Modules.Dispatch.Application.Realtime;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Dispatch.Domain;
using Dokoon.Modules.Dispatch.Infrastructure;
using Dokoon.Modules.Dispatch.Infrastructure.Persistence;
using Dokoon.Modules.Ordering.Contracts;
using Microsoft.AspNetCore.Authentication;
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
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<DispatchOptions>>().Value);
        services.AddDokoonRealtime();
        services.TryAddSingleton<IStreamTicketStore, StreamTicketStore>();

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddScoped<ICourierStreamTickets, CourierStreamTickets>();
        services.AddScoped<ICourierStreamSource, CourierStreamSource>();
        services.AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, CourierStreamAuthentication>(
                CourierStreamAuthentication.SchemeName, null);
        services.AddScoped<ICourierPresenceStore, CourierPresenceStore>();
        services.AddScoped<IDashboardCourierPresence, DashboardCourierPresence>();
        services.AddScoped<Dokoon.Modules.Dispatch.Contracts.ICourierOrderAccess, CourierOrderAccess>();
        services.AddScoped<DeliveryJobStore>();
        services.AddScoped<IDeliveryJobStore>(sp => sp.GetRequiredService<DeliveryJobStore>());
        services.AddScoped<INearbyCouriers, NearbyCouriers>();
        services.AddScoped<ICourierNotifier, CourierRealtimeNotifier>();
        services.AddScoped<ICourierEarningPolicy, DefaultEarningPolicy>();
        services.AddScoped<ICourierHistoryStore, CourierHistoryStore>();
        services.AddScoped<ICourierActivityReader, CourierActivityReader>();
        services.AddScoped<CourierFinanceStore>();
        services.AddScoped<ICourierFinanceStore>(sp => sp.GetRequiredService<CourierFinanceStore>());
        services.AddScoped<ICourierCashReader>(sp => sp.GetRequiredService<CourierFinanceStore>());
        services.AddScoped<ICourierStatementLedger, CourierStatementLedger>();
        services.AddScoped<IDispatchWavePolicyStore, DispatchWavePolicyStore>();
        services.AddScoped<OfferWaves>();
        services.AddScoped<OrderDispatchAdminView>();
        services.AddScoped<IOrderDispatchAdminView>(sp => sp.GetRequiredService<OrderDispatchAdminView>());
        services.AddScoped<IOrderDispatchSearchReader>(sp => sp.GetRequiredService<OrderDispatchAdminView>());
        services.AddScoped<INoCourierChoiceLedger, NoCourierChoiceLedger>();
        services.AddScoped<IOrderManualDispatch, OrderManualDispatch>();

        services.AddScoped<OrderEventConsumers>();
        services.AddScoped<IIntegrationEventConsumer<OrderStatusChanged>>(sp => sp.GetRequiredService<OrderEventConsumers>());
        services.AddScoped<IIntegrationEventConsumer<OrderCourierRequested>>(sp => sp.GetRequiredService<OrderEventConsumers>());
        services.AddScoped<IIntegrationEventConsumer<OrderCanceled>>(sp => sp.GetRequiredService<OrderEventConsumers>());
        services.AddScoped<IIntegrationEventConsumer<OrderExpired>>(sp => sp.GetRequiredService<OrderEventConsumers>());

        services.AddScoped<IIntegrationEventConsumer<DeliveryStageChanged>>(sp => sp.GetRequiredService<OrderEventConsumers>());

        services.AddHostedService<OfferWaveScheduler>();
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
        DispatchSettingsEndpoints.Map(v1);
        CourierStatusEndpoints.Map(v1);
        OfferEndpoints.Map(v1);
        CourierStreamEndpoints.Map(v1);
        ActiveDeliveryEndpoints.Map(v1);
        CourierHistoryEndpoints.Map(v1);
        CourierFinanceEndpoints.Map(v1);
    }
}

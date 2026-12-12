using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Realtime;
using Dokoon.Modules.Ordering.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Ordering.Infrastructure.Realtime;

/// <summary>Wires the realtime bus, the ticket store and the outbox-to-frame publisher.</summary>
public static class OrderingRealtimeRegistration
{
    public static IServiceCollection AddOrderingRealtime(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddDokoonRealtime();
        services.AddOptions<OrderStreamOptions>().BindConfiguration("Ordering");
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<OrderStreamOptions>>().Value);
        services.AddSingleton<StreamTicketStore>();
        services.AddScoped<OrderRealtimePublisher>();
        services.AddScoped<IIntegrationEventConsumer<OrderPlaced>>(provider => provider.GetRequiredService<OrderRealtimePublisher>());
        services.AddScoped<IIntegrationEventConsumer<OrderStatusChanged>>(provider => provider.GetRequiredService<OrderRealtimePublisher>());
        services.AddScoped<IIntegrationEventConsumer<OrderCanceled>>(provider => provider.GetRequiredService<OrderRealtimePublisher>());
        services.AddScoped<IIntegrationEventConsumer<OrderExpired>>(provider => provider.GetRequiredService<OrderRealtimePublisher>());
        return services;
    }
}

using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Realtime;
using Dokoon.Modules.Ordering.Application.Realtime;
using Dokoon.Modules.Ordering.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Dokoon.Modules.Ordering.Infrastructure.Realtime;

/// <summary>Wires the realtime bus, the ticket store, the stream ports and the outbox-to-frame publisher.</summary>
public static class OrderingRealtimeRegistration
{
    public static IServiceCollection AddOrderingRealtime(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddDokoonRealtime();
        services.TryAddSingleton<Dokoon.BuildingBlocks.Infrastructure.Realtime.IStreamTicketStore,
            Dokoon.BuildingBlocks.Infrastructure.Realtime.StreamTicketStore>();
        services.AddSingleton<Dokoon.Modules.Ordering.Application.Realtime.IStreamTicketStore, RestaurantStreamTicketStore>();
        services.AddSingleton<IOrderStreamSource, OrderStreamSource>();
        services.AddScoped<IOrderStreamReader, OrderStreamReader>();
        services.AddScoped<OrderRealtimePublisher>();
        services.AddScoped<IIntegrationEventConsumer<OrderPlaced>>(provider => provider.GetRequiredService<OrderRealtimePublisher>());
        services.AddScoped<IIntegrationEventConsumer<OrderCourierRequested>>(provider => provider.GetRequiredService<OrderRealtimePublisher>());
        services.AddScoped<IIntegrationEventConsumer<OrderStatusChanged>>(provider => provider.GetRequiredService<OrderRealtimePublisher>());
        services.AddScoped<IIntegrationEventConsumer<OrderCanceled>>(provider => provider.GetRequiredService<OrderRealtimePublisher>());
        services.AddScoped<IIntegrationEventConsumer<OrderExpired>>(provider => provider.GetRequiredService<OrderRealtimePublisher>());
        return services;
    }
}

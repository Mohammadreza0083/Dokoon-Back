using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Inbox;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.BuildingBlocks.Web;
using Dokoon.Modules.Notifications.Application.Abstractions;
using Dokoon.Modules.Notifications.Application.Broadcasts;
using Dokoon.Modules.Notifications.Application.Inbox;
using Dokoon.Modules.Notifications.Domain;
using Dokoon.Modules.Notifications.Infrastructure;
using Dokoon.Modules.Notifications.Infrastructure.Persistence;
using Dokoon.Modules.Notifications.Infrastructure.Push;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Payments.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Notifications.Endpoints;

/// <summary>Composition entry point of the Notifications module.</summary>
public sealed class NotificationsModule : IModule
{
    /// <inheritdoc />
    public string Name => "Notifications";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddDbContext<NotificationsDbContext>((_, builder) => builder.UseDokoonPostgres(
            configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Database:ConnectionString is required."),
            NotificationsDbContext.SchemaName,
            typeof(NotificationsDbContext).Assembly));
        services.AddKeyedScoped<IUnitOfWork>(Name, (sp, _) => new EfUnitOfWork<NotificationsDbContext>(sp.GetRequiredService<NotificationsDbContext>()));
        services.AddOutboxDispatcher<NotificationsDbContext>();
        services.AddScoped<InboxGuard<NotificationsDbContext>>();
        services.AddScoped<INotificationInbox, NotificationInbox>();
        services.AddSingleton<IAdminBroadcastJobs, DisabledBroadcastJobs>();
        services.AddScoped<INotificationFactory, NotificationFactory>();
        services.AddScoped<NotificationConsumption>();
        services.AddScoped<OrderNotificationConsumers>();
        services.AddScoped<IIntegrationEventConsumer<OrderPlaced>>(sp => sp.GetRequiredService<OrderNotificationConsumers>());
        services.AddScoped<IIntegrationEventConsumer<OrderCourierRequested>>(sp => sp.GetRequiredService<OrderNotificationConsumers>());
        services.AddScoped<IIntegrationEventConsumer<OrderStatusChanged>>(sp => sp.GetRequiredService<OrderNotificationConsumers>());
        services.AddScoped<IIntegrationEventConsumer<OrderCanceled>>(sp => sp.GetRequiredService<OrderNotificationConsumers>());
        services.AddScoped<IIntegrationEventConsumer<OrderExpired>>(sp => sp.GetRequiredService<OrderNotificationConsumers>());
        services.AddScoped<IIntegrationEventConsumer<PaymentRefunded>, PaymentNotificationConsumers>();
        services.AddScoped<IIntegrationEventConsumer<CourierDocumentExpiring>, CourierDocumentNotificationConsumer>();
        services.AddScoped<IIntegrationEventConsumer<ShebaChangeDecided>, ShebaChangeNotificationConsumer>();
        services.AddHostedService<NotificationRetentionJob>();
        services.AddNotificationDelivery();
        services.AddScoped<IIntegrationEventConsumer<Dokoon.Modules.Notifications.Contracts.TicketAnswered>, TicketAnsweredConsumer>();
        services.AddScoped<IIntegrationEventConsumer<NotificationCreated>, NotificationDispatcher>();
        services.AddOptions<NotificationsOptions>().BindConfiguration(Name).ValidateOnStart();
        services.AddSingleton<IValidateOptions<NotificationsOptions>, NotificationsOptionsValidator>();
        var templates = new NotificationTemplates();
        services.AddSingleton<INotificationTemplates>(templates);
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
        AdminBroadcastEndpoints.Map(v1);
        CustomerNotificationEndpoints.Map(v1);
        RestaurantNotificationEndpoints.Map(v1);
        RestaurantPushEndpoints.Map(v1);
    }
}

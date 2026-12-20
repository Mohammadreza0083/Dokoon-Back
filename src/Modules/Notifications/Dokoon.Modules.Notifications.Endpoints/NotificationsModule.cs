using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Infrastructure.Inbox;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.BuildingBlocks.Web;
using Dokoon.Modules.Notifications.Infrastructure;
using Dokoon.Modules.Notifications.Infrastructure.Persistence;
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
        services.AddOptions<NotificationsOptions>().BindConfiguration(Name).ValidateOnStart();
        services.AddSingleton<IValidateOptions<NotificationsOptions>, NotificationsOptionsValidator>();
        var templates = new NotificationTemplates();
        services.AddSingleton<INotificationTemplates>(templates);
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
        CustomerNotificationEndpoints.Map(v1);
        RestaurantNotificationEndpoints.Map(v1);
        RestaurantPushEndpoints.Map(v1);
    }
}

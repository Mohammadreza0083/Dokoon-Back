using Dokoon.Modules.Notifications.Application.Abstractions;
using Dokoon.Modules.Notifications.Application.PushSubscriptions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Notifications.Infrastructure.Push;

public static class NotificationPushRegistration
{
    public static void AddNotificationDelivery(this IServiceCollection services)
    {
        services.AddDataProtection();
        services.AddSingleton<NotificationTargetProtector>();
        services.AddScoped<IRestaurantPushSubscriptions, RestaurantPushSubscriptions>();
        services.AddScoped<PushTargetsResolver>();
        services.AddScoped<RestaurantRealtimeNotifier>();
        services.AddScoped<ISmsNotifier, SmsNotifier>();
        services.AddSingleton<VapidSigner>();
        services.AddSingleton(sp => FcmAccessTokenProvider.FromSettings(
            sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<IOptions<NotificationsOptions>>().Value.Fcm));
        services.AddHttpClient<FcmPushSender>(ConfigureClient)
            .ConfigurePrimaryHttpMessageHandler(CreateHandler).RemoveAllLoggers();
        services.AddHttpClient<WebPushSender>(ConfigureClient)
            .ConfigurePrimaryHttpMessageHandler(CreateHandler).RemoveAllLoggers();
        services.AddScoped<IPushSender>(sp => string.IsNullOrWhiteSpace(sp.GetRequiredService<IOptions<NotificationsOptions>>().Value.Fcm.ProjectId)
            ? new NullPushSender("fcm") : sp.GetRequiredService<FcmPushSender>());
        services.AddScoped<IPushSender>(sp => string.IsNullOrWhiteSpace(sp.GetRequiredService<IOptions<NotificationsOptions>>().Value.WebPush.Subject)
            ? new NullPushSender("webpush") : sp.GetRequiredService<WebPushSender>());
        services.AddSingleton<IPushSender>(new NullPushSender("other"));
    }

    private static void ConfigureClient(HttpClient client)
    {
        client.Timeout = TimeSpan.FromSeconds(10);
        client.MaxResponseContentBufferSize = 64 * 1024;
    }

    private static HttpMessageHandler CreateHandler() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
}

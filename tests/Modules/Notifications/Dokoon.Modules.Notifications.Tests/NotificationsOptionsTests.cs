using Dokoon.Modules.Notifications.Endpoints;
using Dokoon.Modules.Notifications.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Notifications.Tests;

public sealed class NotificationsOptionsTests
{
    [Fact]
    public void Empty_Fcm_project_is_valid()
    {
        var options = new NotificationsOptions { Fcm = new NotificationFcmOptions { ProjectId = string.Empty } };

        new NotificationsOptionsValidator().Validate(null, options).Succeeded.ShouldBeTrue();
    }

    [Fact]
    public void The_empty_values_compose_passes_for_unset_push_settings_are_valid()
    {
        var options = new NotificationsOptions
        {
            Fcm = new NotificationFcmOptions { ProjectId = "", ServiceAccountJson = "" },
            WebPush = new NotificationWebPushOptions { Subject = "", PublicKey = "", PrivateKey = "" },
        };

        new NotificationsOptionsValidator().Validate(null, options).Succeeded.ShouldBeTrue();
    }

    [Theory]
    [InlineData("RetentionDays", "6")]
    [InlineData("RetentionDays", "366")]
    [InlineData("MaxPushSubscriptionsPerRestaurant", "0")]
    [InlineData("MaxPushSubscriptionsPerRestaurant", "51")]
    [InlineData("Fcm:BaseUrl", "http://example.test")]
    [InlineData("WebPush:Subject", "ftp://example.test")]
    public async Task Invalid_setting_rejects_host_startup(string key, string value)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:ConnectionString"] = "Host=localhost;Database=dokoon_options_test",
            [$"Notifications:{key}"] = value,
        });
        new NotificationsModule().AddServices(builder.Services, builder.Configuration, builder.Environment);
        using var host = builder.Build();

        await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync());
    }
}

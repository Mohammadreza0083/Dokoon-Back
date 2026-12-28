using System.Net;
using System.Net.Http.Json;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.Modules.Catalog.Infrastructure.Persistence;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Notifications.Application.Abstractions;
using Dokoon.Modules.Notifications.Contracts;
using Dokoon.Modules.Notifications.Domain;
using Dokoon.Modules.Notifications.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Dokoon.Api.IntegrationTests.Notifications;

public sealed class NotificationDispatchTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    internal static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Customer_preference_controls_push_and_gone_device_is_removed(bool enabled)
    {
        var phone = ApiStackFixture.NewPhone();
        using var customer = await fx.SignedInAsync(phone: phone);
        var user = await new OrderingTestData(fx).Catalog.UserIdOfAsync(phone, Ct);
        using var settings = await customer.PutAsJsonAsync("/v1/me/settings", new { notifyOrders = enabled, notifyPromos = false, notifyNews = false }, Ct);
        settings.EnsureSuccessStatusCode();
        await RegisterAsync(customer, "synthetic-first-device");
        await RegisterAsync(customer, "synthetic-second-device");
        var sender = new RecordingPush("fcm", token => token.Contains("first", StringComparison.Ordinal)
            ? PushOutcome.TokenGone : PushOutcome.Sent);
        await using var host = Host(fx, sender);
        var notification = await SeedAsync(fx, "customer", user, NotificationKinds.OrderAccepted);

        await PublishAsync(host, notification);

        using var scope = host.Services.CreateScope();
        var devices = await scope.ServiceProvider.GetRequiredService<IPushDeviceDirectory>().ForUserAsync(user, Ct);
        devices.Count.ShouldBe(enabled ? 1 : 2);
        sender.Tokens.Count.ShouldBe(enabled ? 2 : 0);
        using var response = await customer.GetAsync("/v1/notifications", Ct);
        response.EnsureSuccessStatusCode();
        (await OrderingTestData.JsonAsync(response, Ct)).GetProperty("items")[0].GetProperty("id").GetGuid()
            .ShouldBe(notification.NotificationId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Rejection_uses_the_configured_transactional_sms_template(bool configured)
    {
        var data = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var placed = await OrderingTestData.PlaceAsync(data.Customer, data.Draft(), Ct);
        placed.EnsureSuccessStatusCode();
        var orderId = (await OrderingTestData.JsonAsync(placed, Ct)).GetProperty("order").GetProperty("id").GetGuid();
        var sms = new RecordingSms();
        await using var host = Host(fx, new RecordingPush("fcm"), sms, configured);
        var notification = await SeedAsync(fx, "customer", data.CustomerId, NotificationKinds.OrderRejected, orderId);

        await PublishAsync(host, notification);

        if (configured)
        {
            var call = sms.Calls.ShouldHaveSingleItem();
            call.Phone.ShouldBe(data.Phone);
            call.Template.ShouldBe("test-rejection");
            call.Values.ShouldHaveSingleItem().ShouldNotBeNullOrWhiteSpace();
        }
        else
        {
            sms.Calls.ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task Restaurant_new_order_reaches_the_web_push_subscription()
    {
        var data = await new OrderingTestData(fx).CheckoutAsync(Ct);
        var token = RestaurantPushSubscribeTests.Subscription("https://fcm.googleapis.com/push/test");
        using var subscription = await data.Manager.PostAsJsonAsync("/v1/r/push/subscribe",
            new { provider = "webpush", token }, Ct);
        subscription.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var sender = new RecordingPush("webpush");
        await using var host = Host(fx, sender);
        var notification = await SeedAsync(fx, "restaurant", data.Restaurant.Id, NotificationKinds.RestaurantNewOrder);

        await PublishAsync(host, notification);

        sender.Tokens.ShouldBe([token]);
    }

    [Fact]
    public async Task A_manager_transfer_removes_the_old_subscription_and_sends_only_to_the_current_manager()
    {
        var setup = new OrderingTestData(fx);
        var (client, restaurant) = await setup.Catalog.ManagerAsync(await setup.Catalog.CityAsync(Ct), Ct);
        using var formerManager = client;
        var phone = ApiStackFixture.NewPhone();
        using var currentManager = await fx.SignedInAsync("restaurant", phone);
        var currentManagerId = await setup.Catalog.UserIdOfAsync(phone, Ct);

        using var oldSubscription = await formerManager.PostAsJsonAsync("/v1/r/push/subscribe",
            new { provider = "fcm", token = "synthetic-former-manager" }, Ct);
        oldSubscription.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await using var catalog = CatalogDbContext.Create(fx.AppConnection);
        await catalog.Restaurants.Where(row => row.Id == restaurant.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.ManagerUserId, currentManagerId), Ct);
        using var newSubscription = await currentManager.PostAsJsonAsync("/v1/r/push/subscribe",
            new { provider = "fcm", token = "synthetic-current-manager" }, Ct);
        newSubscription.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var sender = new RecordingPush("fcm");
        await using var host = Host(fx, sender);
        var notification = await SeedAsync(fx, "restaurant", restaurant.Id, NotificationKinds.RestaurantNewOrder);
        await PublishAsync(host, notification);

        sender.Tokens.ShouldBe(["synthetic-current-manager"]);
        await using var db = NotificationsDbContext.Create(fx.AppConnection);
        var subscriptions = await db.PushSubscriptions.Where(row => row.RestaurantId == restaurant.Id).ToListAsync(Ct);
        subscriptions.ShouldHaveSingleItem().ManagerUserId.ShouldBe(currentManagerId);
    }

    internal static async Task RegisterAsync(HttpClient customer, string token)
    {
        using var response = await customer.PostAsJsonAsync("/v1/me/devices", new { channel = "fcm", token }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    internal static StackApiFactory Host(ApiStackFixture fx, RecordingPush sender, RecordingSms? sms = null,
        bool configured = false)
        => fx.CreatePaymentApi(configured ? new Dictionary<string, string?>
        {
            ["Notifications:Sms:Templates:order_rejected"] = "test-rejection",
            ["Notifications:Sms:Templates:sheba_change_rejected"] = "test-sheba-rejection",
        } : null, services =>
        {
            services.RemoveAll<IPushSender>();
            services.AddSingleton<IPushSender>(sender);
            services.RemoveAll<ITransactionalSms>();
            services.AddSingleton<ITransactionalSms>(sms ?? new RecordingSms());
        });

    internal static async Task<NotificationCreated> SeedAsync(ApiStackFixture fx, string audience, Guid recipient,
        string kind, Guid? target = null)
    {
        var now = TimeProvider.System.GetUtcNow();
        var notification = Notification.Create(audience, recipient, kind, "Test title", "Test body",
            "order", target, Ids.New(), now);
        // Dispatch this persisted notification through the publisher on the host with test senders.
        notification.ClearDomainEvents();
        await using var db = NotificationsDbContext.Create(fx.AppConnection);
        db.Notifications.Add(notification);
        await db.SaveChangesAsync(Ct);
        return new NotificationCreated(Ids.New(), now, notification.Id);
    }

    internal static Task PublishAsync(StackApiFactory host, NotificationCreated notification)
        => host.Services.GetRequiredService<IOutboxPublisher>().PublishAsync(notification, Ct);

    internal sealed class RecordingPush(string channel, Func<string, PushOutcome>? outcome = null) : IPushSender
    {
        public string Channel => channel;
        public bool Enabled => true;
        public List<string> Tokens { get; } = [];
        public Task<PushOutcome> SendAsync(string token, PushMessage message, CancellationToken ct)
        {
            Tokens.Add(token);
            return Task.FromResult(outcome?.Invoke(token) ?? PushOutcome.Sent);
        }
    }

    internal sealed class RecordingSms : ITransactionalSms
    {
        public List<(string Phone, string Template, IReadOnlyList<string> Values)> Calls { get; } = [];
        public Task SendAsync(string phone, string templateId, IReadOnlyList<string> tokens, CancellationToken ct)
        {
            Calls.Add((phone, templateId, tokens));
            return Task.CompletedTask;
        }
    }
}

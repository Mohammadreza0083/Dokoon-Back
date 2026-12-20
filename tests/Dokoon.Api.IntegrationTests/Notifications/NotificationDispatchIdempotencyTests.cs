using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Modules.Notifications.Application.Abstractions;
using Dokoon.Modules.Notifications.Contracts;
using Dokoon.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static Dokoon.Api.IntegrationTests.Notifications.NotificationDispatchTests;

namespace Dokoon.Api.IntegrationTests.Notifications;

public sealed class NotificationDispatchIdempotencyTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task A_retry_only_sends_to_previously_failed_targets()
    {
        var data = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var order = await OrderingTestData.PlaceAsync(data.Customer, data.Draft(), Ct);
        order.EnsureSuccessStatusCode();
        var id = (await OrderingTestData.JsonAsync(order, Ct)).GetProperty("order").GetProperty("id").GetGuid();
        await RegisterAsync(data.Customer, "synthetic-retry-first");
        await RegisterAsync(data.Customer, "synthetic-retry-second");
        var failed = false;
        var sender = new RecordingPush("fcm", token =>
        {
            if (token == "synthetic-retry-second" && !failed)
            {
                failed = true;
                return PushOutcome.TransientFailure;
            }

            return PushOutcome.Sent;
        });
        var sms = new RecordingSms();
        await using var host = Host(fx, sender, sms, configured: true);
        var notification = await SeedAsync(fx, "customer", data.CustomerId, NotificationKinds.OrderRejected, id);

        await Should.ThrowAsync<InvalidOperationException>(() => PublishAsync(host, notification));
        await PublishAsync(host, notification);
        await PublishAsync(host, notification);

        sender.Tokens.Count(token => token == "synthetic-retry-first").ShouldBe(1);
        sender.Tokens.Count(token => token == "synthetic-retry-second").ShouldBe(2);
        sms.Calls.ShouldHaveSingleItem();
        await using var db = NotificationsDbContext.Create(fx.AppConnection);
        var deliveries = await db.Deliveries.Where(delivery => delivery.NotificationId == notification.NotificationId)
            .ToListAsync(Ct);
        deliveries.Count.ShouldBe(3);
        deliveries.ShouldAllBe(delivery => delivery.Status == "sent");
    }
}

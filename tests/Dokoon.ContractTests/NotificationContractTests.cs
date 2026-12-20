using System.Text.Json.Nodes;
using Dokoon.Api.IntegrationTests;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Modules.Notifications.Domain;
using Dokoon.Modules.Notifications.Infrastructure.Persistence;
using Dokoon.SharedKernel;

namespace Dokoon.ContractTests;

public sealed class NotificationContractTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task Both_inboxes_match_the_pinned_response_schemas()
    {
        var ct = TestContext.Current.CancellationToken;
        var data = await new OrderingTestData(fx).CheckoutAsync(ct);
        var now = TimeProvider.System.GetUtcNow();
        await using var db = NotificationsDbContext.Create(fx.AppConnection);
        db.Notifications.AddRange(
            Notification.Create("customer", data.CustomerId, "test", "Title", "Body", "order", Ids.New(), Ids.New(), now),
            Notification.Create("customer", data.CustomerId, "test", "Title", "Body", null, null, Ids.New(), now),
            Notification.Create("restaurant", data.Restaurant.Id, "test", "Title", "Text", "order", Ids.New(), Ids.New(), now));
        await db.SaveChangesAsync(ct);

        var customer = JsonNode.Parse(await data.Customer.GetStringAsync("/v1/notifications", ct))!;
        customer["items"]!.AsArray().Count.ShouldBe(2);
        ContractDocument.Load("customer").Validate("NotificationPage", customer).IsValid.ShouldBeTrue(customer.ToJsonString());

        var restaurant = JsonNode.Parse(await data.Manager.GetStringAsync("/v1/r/notifications", ct))!;
        restaurant.AsArray().Count.ShouldBe(1);
        ContractDocument.Load("restaurant").ValidateResponse("/r/notifications", "get", "200", restaurant)
            .IsValid.ShouldBeTrue(restaurant.ToJsonString());
    }
}

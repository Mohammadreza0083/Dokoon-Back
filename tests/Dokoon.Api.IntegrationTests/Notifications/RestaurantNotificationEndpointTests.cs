using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Catalog;
using Dokoon.Modules.Notifications.Infrastructure.Persistence;

namespace Dokoon.Api.IntegrationTests.Notifications;

public sealed class RestaurantNotificationEndpointTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string Path = "/v1/r/notifications";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_manager_lists_and_reads_only_their_restaurants_notifications()
    {
        var catalog = new CatalogTestData(fx);
        var city = await catalog.CityAsync(Ct);
        var (manager, restaurant) = await catalog.ManagerAsync(city, Ct);
        var (other, otherRestaurant) = await catalog.ManagerAsync(city, Ct);
        using var managerClient = manager;
        using var otherClient = other;
        using var customer = await fx.SignedInAsync();
        var now = TimeProvider.System.GetUtcNow();
        await using var db = NotificationsDbContext.Create(fx.AppConnection);
        var mine = CustomerNotificationEndpointTests.Add(db, "restaurant", restaurant.Id, now);
        var foreign = CustomerNotificationEndpointTests.Add(db, "restaurant", otherRestaurant.Id, now);
        await db.SaveChangesAsync(Ct);

        var items = await manager.GetFromJsonAsync<JsonElement[]>(Path, Ct);
        var item = items.ShouldHaveSingleItem();
        item.GetProperty("id").GetGuid().ShouldBe(mine.Id);
        item.GetProperty("title").GetString().ShouldBe("Title");
        item.GetProperty("text").GetString().ShouldBe("Body");
        item.GetProperty("createdAt").GetDateTimeOffset().ShouldBe(now.AddTicks(-(now.Ticks % 10)));
        item.GetProperty("unread").GetBoolean().ShouldBeTrue();

        (await manager.PostAsJsonAsync(Path + "/read", new { ids = new[] { foreign.Id } }, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await manager.GetFromJsonAsync<JsonElement[]>(Path, Ct)).ShouldHaveSingleItem().GetProperty("unread").GetBoolean().ShouldBeTrue();
        (await other.GetFromJsonAsync<JsonElement[]>(Path, Ct)).ShouldHaveSingleItem().GetProperty("unread").GetBoolean().ShouldBeTrue();

        using var invalidBody = new StringContent("""{"ids":null}""", System.Text.Encoding.UTF8, "application/json");
        using var invalid = await manager.PostAsync(Path + "/read", invalidBody, Ct);
        invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await manager.GetFromJsonAsync<JsonElement[]>(Path, Ct)).ShouldHaveSingleItem().GetProperty("unread").GetBoolean().ShouldBeTrue();

        (await manager.PostAsJsonAsync(Path + "/read", new { }, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await manager.GetFromJsonAsync<JsonElement[]>(Path, Ct)).ShouldHaveSingleItem().GetProperty("unread").GetBoolean().ShouldBeFalse();
        (await other.GetFromJsonAsync<JsonElement[]>(Path, Ct)).ShouldHaveSingleItem().GetProperty("unread").GetBoolean().ShouldBeTrue();
        (await customer.GetAsync(Path, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}

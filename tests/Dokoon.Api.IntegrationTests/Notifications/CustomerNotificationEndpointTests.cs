using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Modules.Notifications.Domain;
using Dokoon.Modules.Notifications.Infrastructure.Persistence;
using Dokoon.SharedKernel;

namespace Dokoon.Api.IntegrationTests.Notifications;

public sealed class CustomerNotificationEndpointTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string Path = "/v1/notifications";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task List_and_read_are_scoped_to_the_customer_and_page_with_tied_timestamps()
    {
        using var customer = await fx.SignedInAsync();
        using var other = await fx.SignedInAsync();
        var customerId = await UserIdAsync(customer);
        var otherId = await UserIdAsync(other);
        var now = TimeProvider.System.GetUtcNow();
        await using var db = NotificationsDbContext.Create(fx.AppConnection);
        var own = Enumerable.Range(0, 25).Select(_ => Add(db, "customer", customerId, now)).ToArray();
        var foreign = Add(db, "customer", otherId, now);
        Add(db, "restaurant", customerId, now);
        await db.SaveChangesAsync(Ct);

        var first = await customer.GetFromJsonAsync<JsonElement>(Path, Ct);
        var cursor = first.GetProperty("nextCursor").GetString();
        cursor.ShouldNotBeNullOrWhiteSpace();
        var second = await customer.GetFromJsonAsync<JsonElement>(Path + "?cursor=" + cursor, Ct);
        first.GetProperty("items").GetArrayLength().ShouldBe(20);
        second.GetProperty("items").GetArrayLength().ShouldBe(5);
        second.GetProperty("nextCursor").ValueKind.ShouldBe(JsonValueKind.Null);
        var items = first.GetProperty("items").EnumerateArray().Concat(second.GetProperty("items").EnumerateArray()).ToArray();
        items.Select(item => item.GetProperty("id").GetGuid()).ShouldBe(own.Select(item => item.Id).OrderDescending());
        items[0].GetProperty("title").GetString().ShouldBe("Title");
        items[0].GetProperty("body").GetString().ShouldBe("Body");
        items[0].GetProperty("createdAt").GetDateTimeOffset().ShouldBe(now.AddTicks(-(now.Ticks % 10)));
        items[0].GetProperty("target").GetProperty("screen").GetString().ShouldBe("order");
        items.ShouldAllBe(item => !item.GetProperty("read").GetBoolean());

        (await customer.PostAsJsonAsync(Path + "/read", new { ids = new[] { own[0].Id, foreign.Id } }, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await db.Entry(own[0]).ReloadAsync(Ct);
        await db.Entry(own[1]).ReloadAsync(Ct);
        await db.Entry(foreign).ReloadAsync(Ct);
        own[0].ReadAt.ShouldNotBeNull();
        own[1].ReadAt.ShouldBeNull();
        foreign.ReadAt.ShouldBeNull();

        var firstRead = own[0].ReadAt;
        (await customer.PostAsJsonAsync(Path + "/read", new { all = true }, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        foreach (var notification in own)
        {
            await db.Entry(notification).ReloadAsync(Ct);
            notification.ReadAt.ShouldNotBeNull();
        }
        own[0].ReadAt.ShouldBe(firstRead);
    }

    [Fact]
    public async Task Invalid_reads_and_cursors_fail_and_the_inbox_requires_authentication()
    {
        using var anonymous = fx.Api.Client();
        using var customer = await fx.SignedInAsync();
        (await anonymous.GetAsync(Path, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await anonymous.PostAsJsonAsync(Path + "/read", new { all = true }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await customer.PostAsJsonAsync(Path + "/read", new { }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await customer.PostAsJsonAsync(Path + "/read", new { ids = Enumerable.Range(0, 101).Select(_ => Ids.New()) }, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await customer.GetAsync(Path + "?cursor=invalid", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private static async Task<Guid> UserIdAsync(HttpClient client)
        => (await client.GetFromJsonAsync<JsonElement>("/v1/me", Ct)).GetProperty("id").GetGuid();

    internal static Notification Add(NotificationsDbContext db, string audience, Guid recipient, DateTimeOffset now)
    {
        var notification = Notification.Create(audience, recipient, "test", "Title", "Body", "order", Ids.New(), Ids.New(), now);
        db.Notifications.Add(notification);
        return notification;
    }
}

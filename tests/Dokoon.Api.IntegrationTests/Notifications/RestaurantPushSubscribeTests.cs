using System.Buffers.Text;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Catalog;
using Dokoon.Modules.Notifications.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Api.IntegrationTests.Notifications;

public sealed class RestaurantPushSubscribeTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string Path = "/v1/r/push/subscribe";
    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly CatalogTestData _catalog = new(fx);

    [Fact]
    public async Task Registers_a_valid_subscription_once_and_keeps_its_token_private()
    {
        var (client, restaurant) = await _catalog.ManagerAsync(await _catalog.CityAsync(Ct), Ct);
        using var manager = client;
        var endpoint = "https://fcm.googleapis.com/push/" + Ids.New().ToString("N");
        var token = Subscription(endpoint);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var response = await manager.PostAsJsonAsync(Path, new { provider = "webpush", token }, Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        await using var db = NotificationsDbContext.Create(fx.AppConnection);
        var rows = await db.PushSubscriptions.Where(row => row.RestaurantId == restaurant.Id).ToListAsync(Ct);
        var subscription = rows.ShouldHaveSingleItem();
        subscription.Channel.ShouldBe("webpush");
        subscription.ProtectedToken.ShouldNotBeNullOrEmpty();
        subscription.ProtectedToken.ShouldNotContain(endpoint);
        subscription.ProtectedToken.ShouldNotBe(token);
        subscription.TokenHash.ShouldNotBeNullOrEmpty();
        subscription.TokenHash.ShouldNotBe(token);
        fx.Api.Logs.Events.Select(log => log.ToString() ?? string.Empty).Any(log => log.Contains(endpoint, StringComparison.Ordinal)).ShouldBeFalse();
    }

    [Fact]
    public async Task Equivalent_web_push_json_refreshes_the_same_subscription()
    {
        var (client, restaurant) = await _catalog.ManagerAsync(await _catalog.CityAsync(Ct), Ct);
        using var manager = client;
        var token = Subscription("https://fcm.googleapis.com/push/canonical");
        using var document = JsonDocument.Parse(token);
        var keys = document.RootElement.GetProperty("keys");
        var reordered = JsonSerializer.Serialize(new
        {
            keys = new { auth = keys.GetProperty("auth").GetString(), p256dh = keys.GetProperty("p256dh").GetString() },
            endpoint = "https://FCM.GOOGLEAPIS.COM:443/push/canonical",
            expirationTime = (long?)null,
        }, IndentedJson);

        await using var db = NotificationsDbContext.Create(fx.AppConnection);
        using var first = await manager.PostAsJsonAsync(Path, new { provider = "webpush", token }, Ct);
        first.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var existing = await db.PushSubscriptions.AsNoTracking().SingleAsync(row => row.RestaurantId == restaurant.Id, Ct);

        using var second = await manager.PostAsJsonAsync(Path, new { provider = "webpush", token = reordered }, Ct);
        second.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var updated = await db.PushSubscriptions.AsNoTracking().SingleAsync(row => row.RestaurantId == restaurant.Id, Ct);
        updated.Id.ShouldBe(existing.Id);
        updated.TokenHash.ShouldBe(existing.TokenHash);
    }

    [Theory]
    [InlineData("webpush", "http://fcm.googleapis.com/push/test")]
    [InlineData("webpush", "https://169.254.169.254/push/test")]
    [InlineData("other", "https://fcm.googleapis.com/push/test")]
    public async Task Rejects_an_invalid_subscription(string provider, string endpoint)
    {
        var (client, _) = await _catalog.ManagerAsync(await _catalog.CityAsync(Ct), Ct);
        using var manager = client;

        using var response = await manager.PostAsJsonAsync(Path, new { provider, token = Subscription(endpoint) }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Requires_a_restaurant_session()
    {
        using var anonymous = fx.Api.Client();
        using var customer = await fx.SignedInAsync();
        var payload = new { provider = "webpush", token = Subscription("https://fcm.googleapis.com/push/test") };

        using var unsigned = await anonymous.PostAsJsonAsync(Path, payload, Ct);
        using var forbidden = await customer.PostAsJsonAsync(Path, payload, Ct);

        unsigned.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Keeps_the_ten_newest_subscriptions()
    {
        var (client, restaurant) = await _catalog.ManagerAsync(await _catalog.CityAsync(Ct), Ct);
        using var manager = client;
        await using var api = fx.CreatePaymentApi(new Dictionary<string, string?>
        {
            ["RateLimiting:Budgets:RegisterDevice"] = "100",
        });
        using var subscriber = api.Client();
        subscriber.DefaultRequestHeaders.Authorization = manager.DefaultRequestHeaders.Authorization;

        await RegisterFcmAsync(subscriber);
        await using var db = NotificationsDbContext.Create(fx.AppConnection);
        var oldest = await db.PushSubscriptions.Where(row => row.RestaurantId == restaurant.Id).Select(row => row.Id).SingleAsync(Ct);
        for (var remaining = 0; remaining < 10; remaining++)
        {
            await RegisterFcmAsync(subscriber);
        }

        var ids = await db.PushSubscriptions.Where(row => row.RestaurantId == restaurant.Id).Select(row => row.Id).ToListAsync(Ct);
        ids.Count.ShouldBe(10);
        ids.ShouldNotContain(oldest);
    }

    internal static string Subscription(string endpoint)
    {
        using var key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var publicKey = key.ExportParameters(includePrivateParameters: false).Q;
        return JsonSerializer.Serialize(new
        {
            endpoint,
            keys = new
            {
                p256dh = Base64Url.EncodeToString([4, .. publicKey.X!, .. publicKey.Y!]),
                auth = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16)),
            },
        });
    }

    private static async Task RegisterFcmAsync(HttpClient manager)
    {
        var token = "synthetic-device-" + Ids.New().ToString("N");
        using var response = await manager.PostAsJsonAsync(Path, new { provider = "fcm", token }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }
}

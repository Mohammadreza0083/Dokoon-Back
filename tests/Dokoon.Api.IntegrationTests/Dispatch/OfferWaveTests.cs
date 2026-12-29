using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Catalog;
using Dokoon.Api.IntegrationTests.Onboarding;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.Modules.Onboarding.Infrastructure.Persistence;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Api.IntegrationTests.Dispatch;

public sealed class OfferWaveTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly DispatchOfferTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Legacy_order_without_a_provider_snapshot_waits_for_ready()
    {
        using var order = await _data.PlaceAsync();
        using var courier = await _data.OnlineCourierAsync(order);
        await _data.SetProviderAsync(order.Id, null);
        await DispatchOfferTestData.RestaurantAcceptAsync(order);

        await DispatchOfferTestData.EventuallyAsync(() => _data.PreparingEventProcessedAsync(order.Id));

        (await _data.JobCountAsync(order.Id)).ShouldBe(0);
        (await DispatchOfferTestData.ListAsync(courier.Client)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Dokoon_ready_offers_to_a_courier_one_kilometer_away_but_not_ten()
    {
        using var order = await _data.PrepareAsync();
        using var nearby = await _data.OnlineCourierAsync(order, distanceKm: 1);
        using var far = await _data.OnlineCourierAsync(order, distanceKm: 10);

        await DispatchOfferTestData.ReadyAsync(order);

        var offer = await DispatchOfferTestData.WaitForOfferAsync(nearby.Client);
        (await _data.OfferLifetimeAsync(offer.GetProperty("id").GetGuid())).ShouldBe(TimeSpan.FromSeconds(60));
        (await _data.OfferCountAsync(order.Id, far.Id)).ShouldBe(0);
        (await DispatchOfferTestData.ListAsync(far.Client)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Ready_excludes_a_courier_with_a_three_minute_old_location()
    {
        using var order = await _data.PrepareAsync();
        using var fresh = await _data.OnlineCourierAsync(order);
        using var stale = await _data.OnlineCourierAsync(order, at: TimeProvider.System.GetUtcNow().AddMinutes(-3));

        await DispatchOfferTestData.ReadyAsync(order);

        await DispatchOfferTestData.WaitForOfferAsync(fresh.Client);
        (await _data.OfferCountAsync(order.Id, stale.Id)).ShouldBe(0);
    }

    [Fact]
    public async Task Ready_excludes_a_suspended_courier()
    {
        using var order = await _data.PrepareAsync();
        using var eligible = await _data.OnlineCourierAsync(order);
        using var suspended = await _data.OnlineCourierAsync(order);
        await _data.SuspendAsync(suspended.Id);

        await DispatchOfferTestData.ReadyAsync(order);

        await DispatchOfferTestData.WaitForOfferAsync(eligible.Client);
        (await _data.OfferCountAsync(order.Id, suspended.Id)).ShouldBe(0);
    }

    [Fact]
    public async Task Ready_excludes_a_courier_with_an_active_job()
    {
        using var first = await _data.PrepareAsync();
        using var busy = await _data.OnlineCourierAsync(first);
        await DispatchOfferTestData.ReadyAsync(first);
        var firstOffer = await DispatchOfferTestData.WaitForOfferAsync(busy.Client);
        using var accepted = await DispatchOfferTestData.AcceptAsync(busy.Client, firstOffer.GetProperty("id").GetGuid());
        accepted.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var next = await _data.PrepareAsync(first.Checkout);
        using var free = await _data.OnlineCourierAsync(next);
        await DispatchOfferTestData.ReadyAsync(next);

        await DispatchOfferTestData.WaitForOfferAsync(free.Client);
        (await _data.OfferCountAsync(next.Id, busy.Id)).ShouldBe(0);
    }

    [Fact]
    public async Task Expiry_opens_wave_two_for_couriers_within_six_kilometers()
    {
        using var order = await _data.PrepareAsync();
        using var first = await _data.OnlineCourierAsync(order);
        using var second = await _data.OnlineCourierAsync(order, distanceKm: 4);
        await DispatchOfferTestData.ReadyAsync(order);
        var firstOffer = await DispatchOfferTestData.WaitForOfferAsync(first.Client);
        (await DispatchOfferTestData.ListAsync(second.Client)).ShouldBeEmpty();

        var expiresAt = firstOffer.GetProperty("expiresAt").GetDateTimeOffset();
        var clock = new FakeTimeProvider(expiresAt.AddSeconds(-20));
        await using var timedApi = _data.WithClock(clock);
        using var timedFirst = DispatchOfferTestData.CopySession(timedApi, first.Client);
        using var timedSecond = DispatchOfferTestData.CopySession(timedApi, second.Client);
        await DispatchOfferTestData.ReportAsync(timedFirst, order, 1, clock.GetUtcNow());
        await DispatchOfferTestData.ReportAsync(timedSecond, order, 4, clock.GetUtcNow());
        clock.Advance(TimeSpan.FromSeconds(25));

        (await DispatchOfferTestData.WaitForOfferAsync(timedSecond)).GetProperty("wave").GetInt32().ShouldBe(2);
        var repeated = (await DispatchOfferTestData.ListAsync(timedFirst)).ShouldHaveSingleItem();
        repeated.GetProperty("id").GetGuid().ShouldNotBe(firstOffer.GetProperty("id").GetGuid());
        repeated.GetProperty("wave").GetInt32().ShouldBe(2);
        (await _data.OfferCountAsync(order.Id, first.Id)).ShouldBe(2);
    }

    [Fact]
    public async Task Accepted_dokoon_order_starts_before_ready_if_its_provider_was_snapshotted()
    {
        using var order = await _data.PlaceAsync();
        await _data.SetProviderAsync(order.Id, "loghmechi");
        using var courier = await _data.OnlineCourierAsync(order);
        // The search must become due before the courier's fifteen-minute access session ends on the fake clock.
        await DispatchOfferTestData.RestaurantAcceptAsync(order, prepMinutes: 10);
        await DispatchOfferTestData.EventuallyAsync(async () => await _data.JobCountAsync(order.Id) == 1);
        (await DispatchOfferTestData.ListAsync(courier.Client)).ShouldBeEmpty();

        var due = await _data.SearchDueAsync(order.Id);
        var clock = new FakeTimeProvider(due.AddSeconds(-5));
        await using var timedApi = _data.WithClock(clock);
        using var session = DispatchOfferTestData.CopySession(timedApi, courier.Client);
        await DispatchOfferTestData.ReportAsync(session, order, 1, clock.GetUtcNow());
        clock.Advance(TimeSpan.FromSeconds(10));
        var offer = await DispatchOfferTestData.WaitForOfferAsync(session);
        offer.GetProperty("wave").GetInt32().ShouldBe(1);
        offer.GetProperty("expiresAt").GetDateTimeOffset().ShouldBe(clock.GetUtcNow().AddMinutes(1));
    }

    [Fact]
    public async Task Completing_all_three_windows_sets_not_found_once_and_search_continues()
    {
        using var order = await _data.PrepareAsync();
        using var courier = await _data.OnlineCourierAsync(order);
        await DispatchOfferTestData.ReadyAsync(order);
        var first = await DispatchOfferTestData.WaitForOfferAsync(courier.Client);

        var clock = new FakeTimeProvider(first.GetProperty("expiresAt").GetDateTimeOffset().AddSeconds(-5));
        await using var timedApi = _data.WithClock(clock);
        using var session = DispatchOfferTestData.CopySession(timedApi, courier.Client);
        (await DispatchOfferTestData.ListAsync(session)).ShouldHaveSingleItem();
        (await _data.DispatchEventCountAsync<DeliveryStuck>(order.Id)).ShouldBe(0);

        for (int next = 2; next <= 5; next++)
        {
            var end = await _data.WaveEndsAsync(order.Id);
            // The location endpoint admits one report per three real seconds, which the fake clock does not move.
            await _data.RefreshLocationAsync(courier.Id, clock.GetUtcNow());
            clock.Advance(end.AddSeconds(5) - clock.GetUtcNow());
            await DispatchOfferTestData.EventuallyAsync(async () => await _data.WaveAsync(order.Id) == next);
            if (next <= 3)
            {
                (await _data.DispatchEventCountAsync<DeliveryStuck>(order.Id)).ShouldBe(0);
            }
        }

        (await _data.DispatchEventCountAsync<DeliveryStuck>(order.Id)).ShouldBe(1);
        using var detail = await order.Checkout.Customer.GetAsync($"/v1/orders/{order.Id}", Ct);
        detail.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await OrderingTestData.JsonAsync(detail, Ct)).GetProperty("dispatch").GetProperty("state")
            .GetString().ShouldBe("NOT_FOUND");
    }

    [Fact]
    public async Task Courier_acceptance_and_customer_pickup_claim_cannot_both_win()
    {
        using var order = await _data.PrepareAsync();
        using var courier = await _data.OnlineCourierAsync(order);
        await DispatchOfferTestData.ReadyAsync(order);
        var offer = await DispatchOfferTestData.WaitForOfferAsync(courier.Client);
        await _data.SetSearchExhaustedAsync(order.Id);

        var key = Ids.New().ToString();
        var responses = await Task.WhenAll(
            DispatchOfferTestData.AcceptAsync(courier.Client, offer.GetProperty("id").GetGuid()),
            DispatchOfferTestData.ChoosePickupAsync(order, key));
        using var acceptance = responses[0];
        using var pickup = responses[1];
        if (acceptance.IsSuccessStatusCode)
        {
            pickup.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await OrderingTestData.JsonAsync(pickup, Ct)).GetProperty("code").GetString().ShouldBe("COURIER_FOUND");
            (await _data.AssignedCourierAsync(order.Id)).ShouldBe(courier.Id);
            (await _data.DispatchEventCountAsync<NoCourierChoiceClaimed>(order.Id)).ShouldBe(0);
        }
        else
        {
            acceptance.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            pickup.StatusCode.ShouldBe(HttpStatusCode.OK);
            var result = await OrderingTestData.JsonAsync(pickup, Ct);
            result.GetProperty("fulfillmentType").GetString().ShouldBe("PICKUP");
            result.GetProperty("totals").GetProperty("fee").GetInt64().ShouldBe(0);
            using var replay = await DispatchOfferTestData.ChoosePickupAsync(order, key);
            replay.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await _data.DispatchEventCountAsync<NoCourierChoiceClaimed>(order.Id)).ShouldBe(1);
        }
    }
}

internal sealed class DispatchOfferTestData(ApiStackFixture fx)
{
    internal const string OffersPath = "/v1/c/offers";
    internal const string CourierName = "Test Courier";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(5);

    internal sealed record OrderSession(CheckoutFixture Checkout, Guid Id, bool OwnsCheckout) : IDisposable
    {
        public void Dispose()
        {
            if (OwnsCheckout)
            {
                Checkout.Customer.Dispose();
                Checkout.Manager.Dispose();
            }
        }
    }

    internal sealed record CourierSession(HttpClient Client, Guid Id, string Phone) : IDisposable
    {
        public void Dispose() => Client.Dispose();
    }

    internal async Task<OrderSession> PlaceAsync(CheckoutFixture? existingCheckout = null)
    {
        var checkout = existingCheckout ?? await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var response = await OrderingTestData.PlaceAsync(checkout.Customer, checkout.Draft(), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var order = (await OrderingTestData.JsonAsync(response, Ct)).GetProperty("order");
        return new OrderSession(checkout, order.GetProperty("id").GetGuid(), existingCheckout is null);
    }

    internal async Task<OrderSession> PrepareAsync(CheckoutFixture? existingCheckout = null)
    {
        var order = await PlaceAsync(existingCheckout);
        await RestaurantAcceptAsync(order);
        return order;
    }

    internal static async Task RestaurantAcceptAsync(OrderSession order, int prepMinutes = 20)
    {
        using var response = await order.Checkout.Manager.PostAsJsonAsync($"/v1/r/orders/{order.Id}/accept", new { prepMinutes }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    internal static async Task ReadyAsync(OrderSession order)
    {
        using var response = await order.Checkout.Manager.PostAsJsonAsync($"/v1/r/orders/{order.Id}/ready", new { courier = "loghmechi" }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    internal async Task<CourierSession> OnlineCourierAsync(OrderSession order, double distanceKm = 1, DateTimeOffset? at = null)
    {
        var phone = ApiStackFixture.NewPhone();
        var (client, _) = await new OnboardingTestData(fx).CourierSignInAsync(phone, Ct);
        var userId = await new CatalogTestData(fx).UserIdOfAsync(phone, Ct);
        var now = TimeProvider.System.GetUtcNow();
        var registration = new IndependentCourierRegistration(CourierName, NationalId.Create("1234567891").Value, "12345678",
            VehicleType.Motorcycle, Sheba.Create(OnboardingTestData.ValidSheba).Value);
        var courier = Courier.RegisterIndependent(userId, registration, now).Value;
        courier.Approve(now).IsSuccess.ShouldBeTrue();
        await using (var db = OnboardingDbContext.Create(fx.AppConnection))
        {
            db.Couriers.Add(courier);
            await db.SaveChangesAsync(Ct);
        }

        using var online = await client.PutAsJsonAsync("/v1/c/status", new { online = true }, Ct);
        online.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ReportAsync(client, order, distanceKm, at);
        return new CourierSession(client, userId, phone);
    }

    internal async Task SuspendAsync(Guid courierId)
    {
        await using var db = OnboardingDbContext.Create(fx.AppConnection);
        var courier = await db.Couriers.SingleAsync(row => row.UserId == courierId, Ct);
        var now = fx.Api.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        courier.Suspend(now).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(Ct);
    }

    internal static async Task ReportAsync(HttpClient client, OrderSession order, double distanceKm, DateTimeOffset? at = null)
    {
        var restaurant = order.Checkout.Restaurant.Location;
        // A degree of latitude is approximately 111 km at every seeded city.
        var location = new { lat = restaurant.Lat + distanceKm / 111d, lng = restaurant.Lng, at };
        using var response = await client.PostAsJsonAsync("/v1/c/location", location, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    internal static async Task<JsonElement[]> ListAsync(HttpClient courier)
    {
        using var response = await courier.GetAsync(OffersPath, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await OrderingTestData.JsonAsync(response, Ct)).EnumerateArray().ToArray();
    }

    internal static async Task<JsonElement> WaitForOfferAsync(HttpClient courier)
    {
        JsonElement[] offers = [];
        await EventuallyAsync(async () => (offers = await ListAsync(courier)).Length > 0);
        return offers.ShouldHaveSingleItem();
    }

    internal static Task<HttpResponseMessage> AcceptAsync(HttpClient courier, Guid offerId)
        => courier.PostAsync($"{OffersPath}/{offerId}/accept", null, Ct);

    internal static async Task<HttpResponseMessage> ChoosePickupAsync(OrderSession order, string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/v1/orders/{order.Id}/no-courier-choice")
        {
            Content = JsonContent.Create(new { choice = "PICKUP" }),
        };
        request.Headers.Add("Idempotency-Key", key);
        return await order.Checkout.Customer.SendAsync(request, Ct);
    }

    internal static async Task EventuallyAsync(Func<Task<bool>> condition)
    {
        var elapsed = Stopwatch.StartNew();
        do
        {
            if (await condition())
                return;
            await Task.Delay(TimeSpan.FromMilliseconds(50), Ct);
        } while (elapsed.Elapsed < WaitLimit);

        throw new TimeoutException("Expected dispatch state did not appear within five seconds.");
    }

    internal WebApplicationFactory<Program> WithClock(FakeTimeProvider clock)
        => fx.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
        }));

    internal static HttpClient CopySession(WebApplicationFactory<Program> api, HttpClient courier)
    {
        var client = api.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = false,
        });
        foreach (var header in courier.DefaultRequestHeaders)
            client.DefaultRequestHeaders.Add(header.Key, header.Value);

        return client;
    }

    internal async Task<bool> PreparingEventProcessedAsync(Guid orderId)
    {
        var type = OutboxMessage.TypeNameOf(typeof(OrderStatusChanged));
        return await ScalarAsync<bool>($"""
            SELECT EXISTS (
                SELECT 1 FROM ordering.outbox_messages
                WHERE type = {type} AND payload->>'OrderId' = {orderId.ToString()}
                  AND payload->>'Status' = 'PREPARING' AND processed_at IS NOT NULL
            ) AS "Value"
            """);
    }

    internal Task<long> JobCountAsync(Guid orderId)
        => ScalarAsync<long>($"""SELECT count(*) AS "Value" FROM dispatch.delivery_jobs WHERE order_id = {orderId}""");

    internal Task<int> WaveAsync(Guid orderId)
        => ScalarAsync<int>($"""SELECT wave AS "Value" FROM dispatch.delivery_jobs WHERE order_id = {orderId}""");

    internal Task<DateTimeOffset> SearchDueAsync(Guid orderId)
        => ScalarAsync<DateTimeOffset>($"""SELECT search_due_at AS "Value" FROM dispatch.delivery_jobs WHERE order_id = {orderId}""");

    internal Task<DateTimeOffset> WaveEndsAsync(Guid orderId)
        => ScalarAsync<DateTimeOffset>($"""SELECT wave_ends_at AS "Value" FROM dispatch.delivery_jobs WHERE order_id = {orderId}""");

    internal async Task SetProviderAsync(Guid orderId, string? provider)
    {
        await using var db = OrderingDbContext.Create(fx.AppConnection);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE ordering.orders SET courier_mode = {provider} WHERE id = {orderId}
            """, Ct);
    }

    internal async Task RefreshLocationAsync(Guid courierId, DateTimeOffset at)
    {
        await using var db = OrderingDbContext.Create(fx.AppConnection);
        (await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dispatch.courier_presence SET located_at = {at} WHERE user_id = {courierId}
            """, Ct)).ShouldBe(1);
    }

    internal async Task SetSearchExhaustedAsync(Guid orderId)
    {
        await using var db = OrderingDbContext.Create(fx.AppConnection);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dispatch.delivery_jobs SET first_cycle_exhausted_at = search_started_at WHERE order_id = {orderId}
            """, Ct);
    }

    internal Task<long> OfferCountAsync(Guid orderId, Guid courierId)
        => ScalarAsync<long>($"""
            SELECT count(*) AS "Value" FROM dispatch.delivery_offers o
            JOIN dispatch.delivery_jobs j ON j.id = o.job_id
            WHERE j.order_id = {orderId} AND o.courier_user_id = {courierId}
            """);

    internal Task<TimeSpan> OfferLifetimeAsync(Guid offerId)
        => ScalarAsync<TimeSpan>($"""
            SELECT expires_at - created_at AS "Value"
            FROM dispatch.delivery_offers WHERE id = {offerId}
            """);

    internal Task<Guid> AssignedCourierAsync(Guid orderId)
        => ScalarAsync<Guid>($"""
            SELECT courier_user_id AS "Value" FROM dispatch.delivery_jobs
            WHERE order_id = {orderId} AND status = 'assigned'
            """);

    internal Task<long> DispatchEventCountAsync<TEvent>(Guid orderId) where TEvent : IDomainEvent
    {
        var type = OutboxMessage.TypeNameOf(typeof(TEvent));
        return ScalarAsync<long>($"""
            SELECT count(*) AS "Value" FROM dispatch.outbox_messages
            WHERE type = {type} AND payload->>'OrderId' = {orderId.ToString()}
            """);
    }

    private async Task<T> ScalarAsync<T>(FormattableString query)
    {
        await using var db = OrderingDbContext.Create(fx.AppConnection);
        return await db.Database.SqlQuery<T>(query).SingleAsync(Ct);
    }
}

using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Catalog;
using Dokoon.Api.IntegrationTests.Onboarding;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.Modules.Dispatch.Infrastructure.Persistence;
using Dokoon.Modules.Geo.Infrastructure.Persistence;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Dispatch;

public sealed class CourierHistoryEndpointTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string History = "/v1/c/orders/history";
    private const long Earn = 12_000;
    private const long CashCollected = 52_000;
    private static readonly string[] CustomerFields = ["custPhone", "custAddress", "phone", "cust", "custName", "customerName"];
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Offer_and_history_use_only_the_public_city_label_for_a_stored_address(bool cityIsPublic)
    {
        var (session, courierId) = await SignInAsync();
        using var courier = session;
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var customer = checkout.Customer;
        using var manager = checkout.Manager;
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var geo = scope.ServiceProvider.GetRequiredService<GeoDbContext>();
        var city = await geo.Cities.SingleAsync(city => city.Id == checkout.City.CityId, Ct);
        if (!cityIsPublic)
        {
            city.Deactivate();
            await geo.SaveChangesAsync(Ct);
        }

        var expectedArea = cityIsPublic ? city.Name : string.Empty;
        var db = scope.ServiceProvider.GetRequiredService<DispatchDbContext>();
        var at = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var order = await SeedOrderAsync(checkout, at, "12 Example Street Apt 4");
        var job = DeliveryJob.Open(order.Id, true, CashCollected, Earn, at);
        job.MirrorOrderStatus("READY");
        var offer = job.StartWave([courierId], at, TimeSpan.FromMinutes(3)).Single();
        db.Set<DeliveryJob>().Add(job);
        await db.SaveChangesAsync(Ct);

        var preview = (await DispatchOfferTestData.ListAsync(courier)).Single();
        preview.GetProperty("toArea").GetString().ShouldBe(expectedArea);

        job.Accept(offer.Id, courierId, at.AddSeconds(1)).IsSuccess.ShouldBeTrue();
        Finish(job, courierId, at);
        await db.SaveChangesAsync(Ct);

        var history = await ReadHistoryAsync(courier, History);
        var item = history.GetProperty("items").EnumerateArray().Single();
        item.GetProperty("toArea").GetString().ShouldBe(expectedArea);
    }

    [Fact]
    public async Task History_pages_25_deliveries_newest_first_and_only_returns_the_signed_in_couriers_jobs()
    {
        var (session, courierId) = await SignInAsync();
        using var courier = session;
        var (otherSession, otherCourierId) = await SignInAsync();
        using var otherCourier = otherSession;
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var customer = checkout.Customer;
        using var manager = checkout.Manager;
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DispatchDbContext>();
        var start = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().AddHours(-1);
        var deliveries = new List<(DateTimeOffset At, int Number)>();

        // Persist finished aggregates directly to avoid driving the full delivery flow over HTTP 25 times.
        for (var index = 0; index < 25; index++)
        {
            var at = start.AddMinutes(index * 7 % 25);
            var order = await SeedOrderAsync(checkout, at);
            var job = AssignedJob(order.Id, courierId, at);
            Finish(job, courierId, at);
            db.Set<DeliveryJob>().Add(job);
            deliveries.Add((at, int.Parse(order.Number, CultureInfo.InvariantCulture)));
        }

        var otherAt = start.AddMinutes(23).AddSeconds(30);
        var otherOrder = await SeedOrderAsync(checkout, otherAt);
        var otherJob = AssignedJob(otherOrder.Id, otherCourierId, otherAt);
        Finish(otherJob, otherCourierId, otherAt);
        db.Set<DeliveryJob>().Add(otherJob);
        await db.SaveChangesAsync(Ct);

        var firstPage = await ReadHistoryAsync(courier, History);
        var firstItems = firstPage.GetProperty("items").EnumerateArray().ToArray();
        firstItems.Length.ShouldBe(20);
        var cursor = firstPage.GetProperty("nextCursor").GetString().ShouldNotBeNull();
        cursor.ShouldNotBeNullOrWhiteSpace();

        var secondPage = await ReadHistoryAsync(courier, $"{History}?cursor={Uri.EscapeDataString(cursor)}");
        var secondItems = secondPage.GetProperty("items").EnumerateArray().ToArray();
        secondItems.Length.ShouldBe(5);
        secondPage.GetProperty("nextCursor").ValueKind.ShouldBe(JsonValueKind.Null);

        var items = firstItems.Concat(secondItems).ToArray();
        var expectedNumbers = deliveries.OrderByDescending(delivery => delivery.At).Select(delivery => delivery.Number);
        items.Select(item => item.GetProperty("no").GetInt32()).ShouldBe(expectedNumbers);
        var times = items.Select(item => item.GetProperty("at").GetDateTimeOffset()).ToArray();
        times.ShouldBe(times.OrderDescending().ToArray());
        items.ShouldAllBe(item => item.GetProperty("status").GetString() == "done");

        var otherPage = await ReadHistoryAsync(otherCourier, History);
        var otherNumber = int.Parse(otherOrder.Number, CultureInfo.InvariantCulture);
        otherPage.GetProperty("items").EnumerateArray().Single().GetProperty("no").GetInt32().ShouldBe(otherNumber);
        otherPage.GetProperty("nextCursor").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_withdrawn_delivery_appears_with_zero_earnings()
    {
        var (session, courierId) = await SignInAsync();
        using var courier = session;
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var customer = checkout.Customer;
        using var manager = checkout.Manager;
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DispatchDbContext>();
        var at = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().AddMinutes(-10);
        var order = await SeedOrderAsync(checkout, at);
        var job = AssignedJob(order.Id, courierId, at);
        job.Withdraw(courierId, "Bike breakdown", at.AddSeconds(2)).IsSuccess.ShouldBeTrue();
        db.Set<DeliveryJob>().Add(job);
        await db.SaveChangesAsync(Ct);

        var page = await ReadHistoryAsync(courier, History);
        var item = page.GetProperty("items").EnumerateArray().Single();
        item.GetProperty("no").GetInt32().ShouldBe(int.Parse(order.Number, CultureInfo.InvariantCulture));
        item.GetProperty("status").GetString().ShouldBe("withdrawn");
        item.GetProperty("earn").GetInt64().ShouldBe(0);
    }

    [Fact]
    public async Task A_malformed_history_cursor_returns_422()
    {
        using var courier = await fx.CourierSignedInAsync();
        using var response = await courier.GetAsync($"{History}?cursor=%21invalid%21", Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    // These tests persist their own delivery jobs, so the Ordering outbox must not create one.
    private Task<Order> SeedOrderAsync(CheckoutFixture checkout, DateTimeOffset at, string addressText = OrderingTestData.AddressText)
        => PersistedOrderTestData.SeedAsync(fx, checkout, OrderStatus.Ready, at, Ct, addressText: addressText, publishEvents: false);

    private async Task<(HttpClient Client, Guid UserId)> SignInAsync()
    {
        var phone = ApiStackFixture.NewPhone();
        var (client, _) = await new OnboardingTestData(fx).CourierSignInAsync(phone, Ct);
        var userId = await new CatalogTestData(fx).UserIdOfAsync(phone, Ct);
        return (client, userId);
    }

    private static DeliveryJob AssignedJob(Guid orderId, Guid courierId, DateTimeOffset at)
    {
        var job = DeliveryJob.Open(orderId, true, CashCollected, Earn, at);
        job.MirrorOrderStatus("READY");
        var offer = job.StartWave([courierId], at, TimeSpan.FromMinutes(3)).Single();
        job.Accept(offer.Id, courierId, at.AddSeconds(1)).IsSuccess.ShouldBeTrue();
        return job;
    }

    private static void Finish(DeliveryJob job, Guid courierId, DateTimeOffset at)
    {
        Guid[] checklist = [Ids.New()];
        job.Advance(DeliveryStage.Pickup, [], checklist, "READY", at.AddSeconds(2)).IsSuccess.ShouldBeTrue();
        job.Advance(DeliveryStage.ToCust, checklist, checklist, "READY", at.AddSeconds(3)).IsSuccess.ShouldBeTrue();
        job.Advance(DeliveryStage.Handover, [], checklist, "ON_THE_WAY", at.AddSeconds(4)).IsSuccess.ShouldBeTrue();
        job.Deliver(courierId, CashCollected, at.AddSeconds(5)).IsSuccess.ShouldBeTrue();
    }

    private static async Task<JsonElement> ReadHistoryAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        AssertNoCustomerDetails(page);
        var json = page.GetRawText();
        json.ShouldNotContain(OrderingTestData.RecipientPhone);
        json.ShouldNotContain(OrderingTestData.AddressText);
        return page;
    }

    private static void AssertNoCustomerDetails(JsonElement node)
    {
        switch (node.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in node.EnumerateObject())
                {
                    CustomerFields.Contains(property.Name, StringComparer.OrdinalIgnoreCase).ShouldBeFalse(property.Name);
                    AssertNoCustomerDetails(property.Value);
                }

                break;
            case JsonValueKind.Array:
                foreach (var item in node.EnumerateArray())
                    AssertNoCustomerDetails(item);

                break;
        }
    }
}

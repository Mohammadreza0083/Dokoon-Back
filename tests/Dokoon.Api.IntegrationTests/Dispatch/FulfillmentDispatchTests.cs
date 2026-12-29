using Dokoon.Api.IntegrationTests.Onboarding;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.Modules.Onboarding.Infrastructure.Persistence;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Api.IntegrationTests.Dispatch;

public sealed class FulfillmentDispatchTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly OrderingTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly TimeSpan WaveTick = TimeSpan.FromSeconds(5);

    [Theory]
    [InlineData("delivery", "own")]
    [InlineData("pickup", null)]
    public async Task Ready_without_Dokoon_courier_creates_neither_job_nor_offer(string fulfillment, string? courierMode)
    {
        var data = await _data.CheckoutAsync(Ct);
        if (courierMode == "own")
        {
            await FulfillmentOrderTestData.UseOwnCourierAsync(data.Manager, Ct);
        }

        var orderId = await PlaceAndAcceptAsync(data, fulfillment);
        var courierId = await SeedOnlineCourierAtRestaurantAsync(data);

        await FulfillmentOrderTestData.ActionAsync(data.Manager, orderId, "ready",
            courierMode is null ? null : new { courier = courierMode }, Ct);
        await WaitForReadyEventAsync(orderId);

        await Task.Delay(WaveTick * 2, TimeProvider.System, Ct);

        (await JobCountAsync(orderId)).ShouldBe(0L);
        await using var db = OrderingDbContext.Create(fx.AppConnection);
        (await db.Database.SqlQuery<long>($"""
            SELECT count(*) AS "Value" FROM dispatch.delivery_offers WHERE courier_user_id = {courierId}
            """).SingleAsync(Ct)).ShouldBe(0L);
    }

    [Fact]
    public async Task Ready_with_Dokoon_courier_creates_one_dispatch_job()
    {
        var data = await _data.CheckoutAsync(Ct);
        var orderId = await PlaceAndAcceptAsync(data, "delivery");

        await FulfillmentOrderTestData.ActionAsync(data.Manager, orderId, "ready", new { courier = "loghmechi" }, Ct);
        await WaitForReadyEventAsync(orderId);

        (await JobCountAsync(orderId)).ShouldBe(1L);
    }

    private static Task<Guid> PlaceAndAcceptAsync(CheckoutFixture data, string fulfillment)
    {
        Guid? address = fulfillment == "pickup" ? null : data.AddressId;
        return FulfillmentOrderTestData.PlaceAndAcceptAsync(data, FulfillmentOrderTestData.Draft(data, fulfillment, address), Ct);
    }

    private async Task<Guid> SeedOnlineCourierAtRestaurantAsync(CheckoutFixture data)
    {
        var phone = ApiStackFixture.NewPhone();
        var (client, _) = await new OnboardingTestData(fx).CourierSignInAsync(phone, Ct);
        using var session = client;
        var userId = await _data.Catalog.UserIdOfAsync(phone, Ct);
        var now = TimeProvider.System.GetUtcNow();
        var courier = Courier.RegisterIndependent(userId, new IndependentCourierRegistration(
            "Test Courier", NationalId.Create("1234567891").Value, "12\u062834567", VehicleType.Car,
            Sheba.Create(OnboardingTestData.ValidSheba).Value), now).Value;
        courier.Approve(now).IsSuccess.ShouldBeTrue();

        await using (var onboarding = OnboardingDbContext.Create(fx.AppConnection))
        {
            onboarding.Set<Courier>().Add(courier);
            await onboarding.SaveChangesAsync(Ct);
        }

        var point = data.Restaurant.Location;
        await using var db = OrderingDbContext.Create(fx.AppConnection);
        (await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dispatch.courier_presence (user_id, online, location, located_at)
            VALUES ({userId}, true, ST_SetSRID(ST_MakePoint({point.Lng}, {point.Lat}), 4326)::geography, {now})
            """, Ct)).ShouldBe(1);
        return userId;
    }

    private async Task WaitForReadyEventAsync(Guid orderId)
    {
        await using var db = OrderingDbContext.Create(fx.AppConnection);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        var eventType = OutboxMessage.TypeNameOf(typeof(OrderStatusChanged));
        var order = orderId.ToString();

        while (!await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
                SELECT 1 FROM ordering.outbox_messages
                WHERE type = {eventType} AND payload ->> 'OrderId' = {order}
                  AND payload ->> 'Status' = 'READY' AND processed_at IS NOT NULL
            ) AS "Value"
            """).SingleAsync(timeout.Token))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), TimeProvider.System, timeout.Token);
        }
    }

    private async Task<long> JobCountAsync(Guid orderId)
    {
        await using var db = OrderingDbContext.Create(fx.AppConnection);
        return await db.Database.SqlQuery<long>($"""
            SELECT count(*) AS "Value" FROM dispatch.delivery_jobs WHERE order_id = {orderId}
            """).SingleAsync(Ct);
    }
}

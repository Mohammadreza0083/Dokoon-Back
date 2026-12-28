using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Onboarding;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.Modules.Dispatch.Infrastructure.Persistence;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.Modules.Onboarding.Infrastructure.Persistence;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Api.IntegrationTests.Dispatch;

public sealed class ActiveDeliveryEndpointTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly ActiveDeliveryTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Courier_without_an_assigned_job_gets_no_content()
    {
        using var courier = await _data.ApprovedCourierAsync(Ct);

        using var active = await courier.GetAsync(ActiveDeliveryTestData.ActivePath, Ct);

        active.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Assigned_order_matches_the_active_order_contract_at_toRest()
    {
        using var assigned = await AssignAsync();

        using var response = await assigned.Courier.GetAsync(ActiveDeliveryTestData.ActivePath, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await OrderingTestData.JsonAsync(response, Ct);
        body.GetProperty("id").GetGuid().ShouldBe(assigned.OrderId);
        body.GetProperty("no").GetInt32().ShouldBe(assigned.Number);
        body.GetProperty("stage").GetString().ShouldBe("toRest");
        body.GetProperty("rest").GetString().ShouldBe(assigned.Checkout.Restaurant.Name);
        body.GetProperty("restAddress").GetString().ShouldBe(assigned.Checkout.Restaurant.AddressText);
        body.GetProperty("restPhone").GetString().ShouldBe(assigned.Checkout.Restaurant.Phone);
        body.GetProperty("cust").GetString().ShouldBe("Sara");
        body.GetProperty("custAddress").GetString().ShouldBe(OrderingTestData.AddressText);
        body.GetProperty("custPhone").GetString().ShouldBe(OrderingTestData.RecipientPhone);
        body.GetProperty("note").GetString().ShouldBe(ActiveDeliveryTestData.Note);
        body.GetProperty("cash").GetBoolean().ShouldBeTrue();
        body.GetProperty("due").GetInt64().ShouldBe(52_000L);
        body.GetProperty("earn").GetInt64().ShouldBe(assigned.OfferEarn);

        var item = Assert.Single(body.GetProperty("items").EnumerateArray());
        item.GetProperty("id").GetGuid().ShouldNotBe(Guid.Empty);
        item.GetProperty("q").GetInt32().ShouldBe(2);
        item.GetProperty("name").GetString().ShouldBe("Pizza");
        var optionText = item.GetProperty("opt").GetString();
        optionText.ShouldNotBeNullOrEmpty();
        optionText.ShouldContain(ActiveDeliveryTestData.OptionName);
    }

    [Fact]
    public async Task Another_courier_gets_404_when_advancing_the_stage()
    {
        using var assigned = await AssignAsync();
        using var otherCourier = await _data.ApprovedCourierAsync(Ct);

        using var response = await otherCourier.PostAsJsonAsync(
            assigned.Path("stage"), new { stage = "pickup" }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Advancing_a_ready_order_to_toCust_updates_the_customer_to_ON_THE_WAY()
    {
        using var assigned = await AssignAsync();
        await ActiveDeliveryTestData.AdvanceAsync(assigned, "pickup", Ct);

        await ActiveDeliveryTestData.AdvanceAsync(assigned, "toCust", Ct, assigned.LineIds);

        await ActiveDeliveryTestData.WaitForCustomerOrderAsync(assigned, order => order.GetProperty("status").GetString() == "ON_THE_WAY",
            "Customer order did not reach ON_THE_WAY", Ct);
    }

    [Fact]
    public async Task Withdrawal_clears_the_assignment_and_offers_the_job_to_another_courier()
    {
        using var assigned = await AssignAsync();
        using var nextCourier = await _data.ApprovedCourierAsync(Ct);
        await ActiveDeliveryTestData.GoOnlineAsync(nextCourier, assigned.Checkout, Ct);

        using var withdrawn = await assigned.Courier.PostAsJsonAsync(
            assigned.Path("withdraw"), new { reason = "Courier breakdown" }, Ct);

        withdrawn.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var active = await assigned.Courier.GetAsync(ActiveDeliveryTestData.ActivePath, Ct);
        active.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ActiveDeliveryTestData.WaitForCustomerOrderAsync(assigned, order => order.GetProperty("courier").ValueKind == JsonValueKind.Null,
            "Customer order kept its withdrawn courier", Ct);

        var offer = await ActiveDeliveryTestData.WaitForOfferAsync(nextCourier, assigned.Checkout.Restaurant.Name, TimeSpan.FromSeconds(15), Ct);
        using var accepted = await nextCourier.PostAsync($"/v1/c/offers/{offer.GetProperty("id").GetGuid()}/accept", null, Ct);
        accepted.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await OrderingTestData.JsonAsync(accepted, Ct)).GetProperty("id").GetGuid().ShouldBe(assigned.OrderId);
    }

    [Fact]
    public async Task Withdrawn_courier_gets_404_when_advancing_the_stage()
    {
        using var assigned = await AssignAsync();
        using var withdrawn = await assigned.Courier.PostAsJsonAsync(
            assigned.Path("withdraw"), new { reason = "Courier breakdown" }, Ct);
        withdrawn.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var response = await assigned.Courier.PostAsJsonAsync(
            assigned.Path("stage"), new { stage = "pickup" }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task OrderCanceled_from_Ordering_notifies_the_courier_and_frees_their_presence()
    {
        using var assigned = await AssignAsync();
        await using var dispatch = DispatchDbContext.Create(fx.AppConnection);
        var job = await dispatch.DeliveryJobs.AsNoTracking().SingleAsync(job => job.OrderId == assigned.OrderId, Ct);
        var courierId = job.CourierUserId.ShouldNotBeNull();
        var presence = await dispatch.CourierPresence.AsNoTracking().SingleAsync(row => row.Id == courierId, Ct);
        presence.ActiveJobId.ShouldBe(job.Id);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        using var ticketResponse = await assigned.Courier.PostAsync("/v1/c/stream/ticket", null, deadline.Token);
        ticketResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        var ticket = (await OrderingTestData.JsonAsync(ticketResponse, deadline.Token)).GetProperty("ticket").GetString();
        ticket.ShouldNotBeNullOrEmpty();
        var websocket = fx.Api.Server.CreateWebSocketClient();
        using var socket = await websocket.ConnectAsync(
            new Uri("wss://localhost/v1/c/stream?ticket=" + Uri.EscapeDataString(ticket)), deadline.Token);

        await PublishOrderCanceledAsync(assigned, deadline.Token);
        var frame = await ReadCancellationAsync(socket, deadline.Token);
        frame.GetProperty("data").GetProperty("orderId").GetGuid().ShouldBe(assigned.OrderId);
        using var active = await assigned.Courier.GetAsync(ActiveDeliveryTestData.ActivePath, deadline.Token);
        active.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var released = await dispatch.CourierPresence.AsNoTracking().SingleAsync(row => row.Id == courierId, deadline.Token);
        released.ActiveJobId.ShouldBeNull();
    }

    [Fact]
    public async Task Reporting_unreachable_on_the_way_to_the_restaurant_returns_STAGE_INVALID()
    {
        using var assigned = await AssignAsync();

        using var unreachable = await assigned.Courier.PostAsync(assigned.Path("unreachable"), null, Ct);

        await OrderingTestData.ErrorAsync(unreachable, HttpStatusCode.Conflict, "STAGE_INVALID", Ct);
    }

    private async Task PublishOrderCanceledAsync(AssignedDelivery assigned, CancellationToken ct)
    {
        var canceled = new OrderCanceled(Ids.New(), TimeProvider.System.GetUtcNow(), assigned.OrderId,
            assigned.Checkout.Restaurant.Id, assigned.Checkout.CustomerId, "admin", "test-cancel");
        await using var ordering = OrderingDbContext.Create(fx.AppConnection);
        ordering.Set<OutboxMessage>().Add(new OutboxMessage
        {
            Id = canceled.EventId,
            OccurredAt = canceled.OccurredAt,
            Type = OutboxMessage.TypeNameOf(typeof(OrderCanceled)),
            Payload = JsonSerializer.Serialize(canceled),
        });
        await ordering.SaveChangesAsync(ct);
    }

    private Task<AssignedDelivery> AssignAsync() => _data.AssignAsync(Ct);

    private static async Task<JsonElement> ReadCancellationAsync(WebSocket socket, CancellationToken ct)
    {
        var buffer = new byte[4096];
        while (true)
        {
            using var frame = new MemoryStream();
            WebSocketReceiveResult result;
            do
            {
                result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
                result.MessageType.ShouldBe(WebSocketMessageType.Text);
                frame.Write(buffer, 0, result.Count);
            } while (!result.EndOfMessage);

            frame.Position = 0;
            using var json = await JsonDocument.ParseAsync(frame, cancellationToken: ct);
            if (json.RootElement.GetProperty("event").GetString() == "order.cancelled")
                return json.RootElement.Clone();
        }
    }
}

internal sealed record AssignedDelivery(
    CheckoutFixture Checkout, HttpClient Courier, Guid OrderId, int Number, long OfferEarn, Guid[] LineIds) : IDisposable
{
    public string Path(string action) => $"/v1/c/orders/{OrderId}/{action}";

    public void Dispose()
    {
        Courier.Dispose();
        Checkout.Customer.Dispose();
        Checkout.Manager.Dispose();
    }
}

internal sealed class ActiveDeliveryTestData(ApiStackFixture fx)
{
    internal const string ActivePath = "/v1/c/orders/active";
    internal const string Note = "Ring the doorbell";
    internal const string OptionName = "Extra cheese";

    private readonly OrderingTestData _ordering = new(fx);
    private readonly OnboardingTestData _onboarding = new(fx);

    internal async Task<AssignedDelivery> AssignAsync(CancellationToken ct)
    {
        var checkout = await _ordering.CheckoutAsync(ct);
        var courier = await ApprovedCourierAsync(ct);
        try
        {
            var order = await SeedPlacedOrderAsync(checkout, ct);
            using var accept = await checkout.Manager.PostAsJsonAsync(
                $"/v1/r/orders/{order.Id}/accept", new { prepMinutes = 20 }, ct);
            accept.StatusCode.ShouldBe(HttpStatusCode.OK);
            await GoOnlineAsync(courier, checkout, ct);
            using var ready = await checkout.Manager.PostAsJsonAsync(
                $"/v1/r/orders/{order.Id}/ready", new { courier = "loghmechi" }, ct);
            ready.StatusCode.ShouldBe(HttpStatusCode.OK);

            var offer = await WaitForOfferAsync(courier, checkout.Restaurant.Name, TimeSpan.FromSeconds(5), ct);
            using var accepted = await courier.PostAsync($"/v1/c/offers/{offer.GetProperty("id").GetGuid()}/accept", null, ct);
            accepted.StatusCode.ShouldBe(HttpStatusCode.OK);
            var active = await OrderingTestData.JsonAsync(accepted, ct);
            active.GetProperty("id").GetGuid().ShouldBe(order.Id);
            var lineIds = active.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid()).ToArray();
            lineIds.Length.ShouldBe(1);
            var assigned = new AssignedDelivery(checkout, courier, order.Id, int.Parse(order.Number, CultureInfo.InvariantCulture),
                offer.GetProperty("earn").GetInt64(), lineIds);
            await WaitForCustomerOrderAsync(assigned, body => body.GetProperty("courier").ValueKind == JsonValueKind.Object,
                "Customer order did not show the assigned courier", ct);
            return assigned;
        }
        catch
        {
            courier.Dispose();
            checkout.Customer.Dispose();
            checkout.Manager.Dispose();
            throw;
        }
    }

    internal async Task<HttpClient> ApprovedCourierAsync(CancellationToken ct)
    {
        var phone = ApiStackFixture.NewPhone();
        var (client, _) = await _onboarding.CourierSignInAsync(phone, ct);
        try
        {
            var userId = await _ordering.Catalog.UserIdOfAsync(phone, ct);
            var now = TimeProvider.System.GetUtcNow();
            var courier = Courier.RegisterIndependent(userId, new IndependentCourierRegistration(
                "Test Courier", NationalId.Create("1234567891").Value, "12345678", VehicleType.Motorcycle,
                Sheba.Create(OnboardingTestData.ValidSheba).Value), now).Value;
            courier.Approve(now).IsSuccess.ShouldBeTrue();
            await using var db = OnboardingDbContext.Create(fx.AppConnection);
            db.Couriers.Add(courier);
            await db.SaveChangesAsync(ct);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    internal static async Task GoOnlineAsync(HttpClient courier, CheckoutFixture checkout, CancellationToken ct)
    {
        using var online = await courier.PutAsJsonAsync("/v1/c/status", new { online = true }, ct);
        online.StatusCode.ShouldBe(HttpStatusCode.OK);
        var location = checkout.Restaurant.Location;
        using var reported = await courier.PostAsJsonAsync("/v1/c/location", new { lat = location.Lat, lng = location.Lng }, ct);
        reported.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    internal static async Task AdvanceAsync(AssignedDelivery assigned, string stage, CancellationToken ct, Guid[]? checkedItems = null)
    {
        var payload = checkedItems is null ? (object)new { stage } : new { stage, checkedItems };
        using var response = await assigned.Courier.PostAsJsonAsync(assigned.Path("stage"), payload, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await OrderingTestData.JsonAsync(response, ct)).GetProperty("stage").GetString().ShouldBe(stage);
    }

    internal static Task<JsonElement> WaitForCustomerOrderAsync(AssignedDelivery assigned, Func<JsonElement, bool> matches,
        string failureMessage, CancellationToken ct)
        => PollAsync(async token =>
        {
            using var response = await assigned.Checkout.Customer.GetAsync($"/v1/orders/{assigned.OrderId}", token);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            var body = await OrderingTestData.JsonAsync(response, token);
            return matches(body) ? body : null;
        }, TimeSpan.FromSeconds(5), failureMessage, ct);

    internal static Task<JsonElement> WaitForOfferAsync(HttpClient courier, string restaurant, TimeSpan timeout, CancellationToken ct)
        => PollAsync(async token =>
        {
            using var response = await courier.GetAsync("/v1/c/offers", token);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            var offers = await OrderingTestData.JsonAsync(response, token);
            foreach (var offer in offers.EnumerateArray())
            {
                if (offer.GetProperty("rest").GetString() == restaurant)
                    return offer;
            }
            return null;
        }, timeout, "No offer arrived for the restaurant", ct);

    private async Task<Order> SeedPlacedOrderAsync(CheckoutFixture checkout, CancellationToken ct)
    {
        await using var db = OrderingDbContext.Create(fx.AppConnection);
        var number = await db.Database.SqlQuery<long>($"SELECT nextval('ordering.order_number_seq') AS \"Value\"").SingleAsync(ct);
        var placedAt = TimeProvider.System.GetUtcNow();
        var restaurant = checkout.Restaurant;
        var address = new OrderAddress(checkout.AddressId, "Home", OrderingTestData.AddressText, null, null,
            checkout.City.At(0.05, 0.05), checkout.City.CityId);
        var line = new OrderLine(checkout.FoodId, "Pizza", 2, 16_000, 32_000, [new(Ids.New(), OptionName, 0)]);
        var order = Order.Place(new OrderPlacement(number.ToString(CultureInfo.InvariantCulture), checkout.CustomerId,
            restaurant.Id, restaurant.Name, restaurant.Location, 0, address, "Sara", OrderingTestData.RecipientPhone, "self",
            [line], 32_000, 20_000, 0, 52_000, 20, 30, Note, placedAt, placedAt.AddMinutes(10)));
        db.Orders.Add(order);
        await db.SaveChangesAsync(ct);
        return order;
    }

    private static async Task<JsonElement> PollAsync(Func<CancellationToken, Task<JsonElement?>> read, TimeSpan timeout,
        string failureMessage, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(timeout);
        using var tick = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        try
        {
            do
            {
                if (await read(deadline.Token) is { } result)
                    return result;
            } while (await tick.WaitForNextTickAsync(deadline.Token));
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            Assert.Fail($"{failureMessage} within {timeout.TotalSeconds} seconds.");
        }

        throw new InvalidOperationException(failureMessage);
    }
}

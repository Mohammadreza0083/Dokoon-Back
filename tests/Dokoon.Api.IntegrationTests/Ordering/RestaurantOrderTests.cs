using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Modules.Content.Domain;
using Dokoon.Modules.Content.Infrastructure.Persistence;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class RestaurantOrderTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly OrderingTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static DateTimeOffset Now => TimeProvider.System.GetUtcNow();
    private const string Path = "/v1/r/orders";

    [Theory]
    [InlineData("new", OrderStatus.Placed, OrderStatus.Placed, OrderStatus.Preparing)]
    [InlineData("prep", OrderStatus.Preparing, OrderStatus.Preparing, OrderStatus.Placed)]
    [InlineData("ready_or_way", OrderStatus.Ready, OrderStatus.OnTheWay, OrderStatus.Delivered)]
    [InlineData("history", OrderStatus.Delivered, OrderStatus.Rejected, OrderStatus.Ready)]
    public async Task The_restaurant_tabs_select_and_order_the_expected_statuses(string tab, OrderStatus olderStatus,
        OrderStatus newerStatus, OrderStatus excluded)
    {
        var data = await _data.CheckoutAsync(Ct);
        var time = Now;
        var older = await PersistedOrderTestData.SeedAsync(fx, data, olderStatus, time.AddMinutes(-3), Ct);
        var newer = await PersistedOrderTestData.SeedAsync(fx, data, newerStatus, time.AddMinutes(-2), Ct);
        await PersistedOrderTestData.SeedAsync(fx, data, excluded, time.AddMinutes(-1), Ct);

        using var response = await data.Manager.GetAsync($"{Path}?tab={tab}", Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var items = (await OrderingTestData.JsonAsync(response, Ct)).GetProperty("items");
        var ids = items.EnumerateArray().Select(item => item.GetProperty("id").GetGuid()).ToArray();
        if (tab == "ready_or_way")
            ids.ShouldBe([older.Id, newer.Id], ignoreOrder: true);
        else
            ids.ShouldBe(tab == "history" ? [newer.Id, older.Id] : [older.Id, newer.Id]);
        items[0].GetProperty("customerName").GetString().ShouldBe("Sara");
        items[0].GetProperty("customerPhoneMasked").GetString().ShouldBe("0912***4567");
        items[0].GetProperty("areaText").GetString().ShouldBe("Central district");
    }

    [Fact]
    public async Task Accept_extend_and_ready_are_visible_to_the_customer_and_handover_requires_a_courier()
    {
        var data = await _data.CheckoutAsync(Ct);
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Placed, Now, Ct);
        var accept = await ActionAsync(data.Manager, order.Id, "accept", new { prepMinutes = 20 });
        accept.GetProperty("status").GetString().ShouldBe("prep");
        var preparing = await CustomerDetailAsync(data, order.Id, "PREPARING", 2);
        var eta = preparing.GetProperty("etaMin").GetInt32();
        eta.ShouldBe(25); // The seeded route uses the five-minute minimum.
        preparing.GetProperty("etaMax").GetInt32().ShouldBe(35);

        await ActionAsync(data.Manager, order.Id, "extend", new { addMinutes = 10 });
        var extended = await CustomerDetailAsync(data, order.Id, "PREPARING", 2);
        extended.GetProperty("etaMin").GetInt32().ShouldBe(eta + 10);
        extended.GetProperty("etaMax").GetInt32().ShouldBe(eta + 20);

        await ActionAsync(data.Manager, order.Id, "ready", new { });
        await CustomerDetailAsync(data, order.Id, "READY", 2);
        using var handover = await data.Manager.PostAsJsonAsync($"{Path}/{order.Id}/handover", new { }, Ct);
        await OrderingTestData.ErrorAsync(handover, HttpStatusCode.Conflict, "COURIER_NOT_ASSIGNED", Ct);
        await CustomerDetailAsync(data, order.Id, "READY", 2);
    }

    [Fact]
    public async Task Handover_with_an_assigned_courier_is_visible_to_the_customer()
    {
        var data = await _data.CheckoutAsync(Ct);
        var now = Now;
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Ready, now, Ct);
        await DispatchConsumerTests.PublishAsync(fx, DispatchConsumerTests.Assigned(order.Id, now.AddSeconds(3)), Ct);

        await ActionAsync(data.Manager, order.Id, "handover", new { });

        await CustomerDetailAsync(data, order.Id, "ON_THE_WAY", 3);
    }

    [Theory]
    [InlineData("accept")]
    [InlineData("reject")]
    [InlineData("cancel")]
    public async Task Preparing_orders_cannot_be_accepted_again_but_reject_and_cancel_both_cancel_them(string action)
    {
        var data = await _data.CheckoutAsync(Ct);
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Preparing, Now, Ct);
        var reason = action == "accept" ? null : await RejectReasonAsync();
        var payload = action == "accept" ? (object)new { prepMinutes = 20 } : new { reasonId = reason };
        using var response = await data.Manager.PostAsJsonAsync($"{Path}/{order.Id}/{action}", payload, Ct);
        if (action is "reject" or "cancel")
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            await CustomerDetailAsync(data, order.Id, "REJECTED", 2);
        }
        else
        {
            await OrderingTestData.ErrorAsync(response, HttpStatusCode.Conflict, "ALREADY_ANSWERED", Ct);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("/accept")]
    [InlineData("/extend")]
    [InlineData("/reject")]
    [InlineData("/cancel")]
    [InlineData("/ready")]
    [InlineData("/handover")]
    public async Task Each_restaurant_order_route_conceals_orders_for_a_different_restaurant(string suffix)
    {
        var data = await _data.CheckoutAsync(Ct);
        var (other, _) = await _data.Catalog.ManagerAsync(data.City, Ct);
        using var otherManager = other;
        var status = suffix switch
        {
            "/extend" or "/cancel" or "/ready" => OrderStatus.Preparing,
            "/handover" => OrderStatus.Ready,
            _ => OrderStatus.Placed,
        };
        var order = await PersistedOrderTestData.SeedAsync(fx, data, status, Now, Ct);
        var url = $"{Path}/{order.Id}{suffix}";
        var payload = suffix switch
        {
            "/accept" => (object)new { prepMinutes = 20 },
            "/extend" => new { addMinutes = 10 },
            "/reject" or "/cancel" => new { reasonId = await RejectReasonAsync() },
            _ => new { },
        };
        using var owner = await data.Manager.GetAsync($"{Path}/{order.Id}", Ct);
        owner.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var response = suffix.Length == 0 ? await otherManager.GetAsync(url, Ct) : await otherManager.PostAsJsonAsync(url, payload, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Customer_and_restaurant_session_without_a_restaurant_cannot_list_orders()
    {
        var data = await _data.CheckoutAsync(Ct);
        using var unmanaged = await fx.SignedInAsync("restaurant");
        using var customer = await data.Customer.GetAsync(Path, Ct);
        using var manager = await unmanaged.GetAsync(Path, Ct);

        customer.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        manager.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Repeated_accept_key_replays_the_successful_response()
    {
        var data = await _data.CheckoutAsync(Ct);
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Placed, Now, Ct);
        var key = Ids.New().ToString();
        using var first = await SendAcceptAsync();
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var second = await SendAcceptAsync();
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        second.Headers.GetValues("Idempotent-Replayed").ShouldBe(["true"]);
        (await second.Content.ReadAsStringAsync(Ct)).ShouldBe(await first.Content.ReadAsStringAsync(Ct));

        async Task<HttpResponseMessage> SendAcceptAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{Path}/{order.Id}/accept")
            { Content = JsonContent.Create(new { prepMinutes = 20 }) };
            request.Headers.Add("Idempotency-Key", key);
            return await data.Manager.SendAsync(request, Ct);
        }
    }

    [Theory]
    [InlineData("new", "2026-10-01", "2026-10-02")]
    [InlineData("history", "2026-01-01", "2026-05-01")]
    public async Task Date_ranges_on_the_new_tab_or_over_92_days_in_history_return_422(string tab, string from, string to)
    {
        var data = await _data.CheckoutAsync(Ct);
        using var response = await data.Manager.GetAsync($"{Path}?tab={tab}&from={from}&to={to}", Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task A_placed_order_can_be_rejected_and_keeps_the_content_label_snapshot()
    {
        var data = await _data.CheckoutAsync(Ct);
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Placed, Now, Ct);
        var reason = await CreateRejectReasonAsync();

        var rejected = await ActionAsync(data.Manager, order.Id, "reject", new { reasonId = reason.Id });

        rejected.GetProperty("status").GetString().ShouldBe("rejected");
        rejected.GetProperty("rejectReason").GetString().ShouldBe(reason.Label);
        await using (var content = ContentDbContext.Create(fx.AppConnection))
        {
            var original = await content.RejectReasons.SingleAsync(item => item.Id == reason.Id, Ct);
            original.Deactivate();
            await content.SaveChangesAsync(Ct);
        }

        using var detail = await data.Manager.GetAsync($"{Path}/{order.Id}", Ct);
        detail.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await OrderingTestData.JsonAsync(detail, Ct)).GetProperty("rejectReason").GetString().ShouldBe(reason.Label);
    }

    [Fact]
    public async Task An_unknown_rejection_reason_returns_unprocessable_entity()
    {
        var data = await _data.CheckoutAsync(Ct);
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Placed, Now, Ct);

        using var response = await data.Manager.PostAsJsonAsync($"{Path}/{order.Id}/reject", new { reasonId = Ids.New() }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        await CustomerDetailAsync(data, order.Id, "PLACED", 0);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(121)]
    public async Task Prep_minutes_outside_5_to_120_returns_unprocessable_entity(int prepMinutes)
    {
        var data = await _data.CheckoutAsync(Ct);
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Placed, Now, Ct);

        using var response = await data.Manager.PostAsJsonAsync($"{Path}/{order.Id}/accept", new { prepMinutes }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    public async Task Added_minutes_outside_1_to_30_returns_unprocessable_entity(int addMinutes)
    {
        var data = await _data.CheckoutAsync(Ct);
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Preparing, Now, Ct);

        using var response = await data.Manager.PostAsJsonAsync($"{Path}/{order.Id}/extend", new { addMinutes }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Prep_time_cannot_exceed_180_minutes()
    {
        var data = await _data.CheckoutAsync(Ct);
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Preparing, Now, Ct, prepMinutes: 120);
        await ActionAsync(data.Manager, order.Id, "extend", new { addMinutes = 30 });
        var atLimit = await ActionAsync(data.Manager, order.Id, "extend", new { addMinutes = 30 });
        atLimit.GetProperty("prepMinutes").GetInt32().ShouldBe(180);

        using var response = await data.Manager.PostAsJsonAsync($"{Path}/{order.Id}/extend", new { addMinutes = 1 }, Ct);

        await OrderingTestData.ErrorAsync(response, HttpStatusCode.UnprocessableEntity, "PREP_TOO_LONG", Ct);
    }

    [Fact]
    public async Task History_uses_Tehran_dates_across_UTC_midnight_boundaries()
    {
        var data = await _data.CheckoutAsync(Ct);
        var tehranMidnightInUtc = new DateTimeOffset(2026, 12, 10, 20, 30, 0, TimeSpan.Zero);
        var included = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Delivered, tehranMidnightInUtc.AddMinutes(15), Ct);
        await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Delivered, tehranMidnightInUtc.AddMinutes(-15), Ct);

        using var response = await data.Manager.GetAsync($"{Path}?tab=history&from=2026-12-11&to=2026-12-11", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var list = await OrderingTestData.JsonAsync(response, Ct);
        list.GetProperty("items").EnumerateArray().Single().GetProperty("id").GetGuid().ShouldBe(included.Id);
    }

    [Fact]
    public async Task Accept_after_deadline_returns_order_expired_before_the_worker_runs()
    {
        var data = await _data.CheckoutAsync(Ct);
        var deadline = Now.AddMinutes(2);
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Placed, deadline.AddMinutes(-10), Ct,
            deadline: deadline);
        var clock = new FakeTimeProvider(deadline.AddSeconds(1));
        await using var timedApi = fx.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
            foreach (var registration in services.Where(service => service.ServiceType == typeof(IHostedService)
                && (service.ImplementationType == typeof(AcceptDeadlineExpirer)
                    || service.ImplementationFactory?.Method.ReturnType == typeof(AcceptDeadlineExpirer))).ToArray())
                services.Remove(registration);
        }));
        using var manager = timedApi.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });
        manager.DefaultRequestHeaders.Authorization = data.Manager.DefaultRequestHeaders.Authorization;

        using var response = await manager.PostAsJsonAsync($"{Path}/{order.Id}/accept", new { prepMinutes = 20 }, Ct);

        await OrderingTestData.ErrorAsync(response, HttpStatusCode.Conflict, "ORDER_EXPIRED", Ct);
    }

    private async Task<string> RejectReasonAsync()
        => (await CreateRejectReasonAsync()).Id.ToString();

    private async Task<RejectReason> CreateRejectReasonAsync()
    {
        await using var db = ContentDbContext.Create(fx.AppConnection);
        var reason = RejectReason.Create("Busy kitchen " + Ids.New().ToString("N")[..8], 1);
        db.RejectReasons.Add(reason);
        await db.SaveChangesAsync(Ct);
        return reason;
    }

    private static async Task<JsonElement> ActionAsync(HttpClient client, Guid id, string action, object body)
    {
        using var response = await client.PostAsJsonAsync($"{Path}/{id}/{action}", body, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await OrderingTestData.JsonAsync(response, Ct);
    }

    private static async Task<JsonElement> CustomerDetailAsync(CheckoutFixture data, Guid id, string status, int step)
    {
        using var response = await data.Customer.GetAsync($"/v1/orders/{id}", Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await OrderingTestData.JsonAsync(response, Ct);
        body.GetProperty("status").GetString().ShouldBe(status);
        body.GetProperty("step").GetInt32().ShouldBe(step);
        return body;
    }
}

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Modules.Catalog.Domain.Menu;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class CustomerOrderTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly OrderingTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static DateTimeOffset Now => TimeProvider.System.GetUtcNow();

    [Theory]
    [InlineData("active", OrderStatus.Ready, OrderStatus.Preparing, OrderStatus.Delivered)]
    [InlineData("past", OrderStatus.Delivered, OrderStatus.Rejected, OrderStatus.Placed)]
    public async Task Order_tabs_paginate_in_reverse_placement_order(string tab, OrderStatus firstStatus, OrderStatus secondStatus,
        OrderStatus excludedStatus)
    {
        var data = await _data.CheckoutAsync(Ct);
        var now = Now;
        var first = await PersistedOrderTestData.SeedAsync(fx, data, firstStatus, now.AddMinutes(-1), Ct);
        var second = await PersistedOrderTestData.SeedAsync(fx, data, secondStatus, now.AddMinutes(-2), Ct);
        await PersistedOrderTestData.SeedAsync(fx, data, excludedStatus, now, Ct);
        var url = $"/v1/orders?tab={tab}&limit=1";

        using var response = await data.Customer.GetAsync(url, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = await OrderingTestData.JsonAsync(response, Ct);
        page.GetProperty("items").EnumerateArray().Single().GetProperty("id").GetGuid().ShouldBe(first.Id);
        var cursor = page.GetProperty("nextCursor").GetString();
        cursor.ShouldNotBeNullOrEmpty();
        using var next = await data.Customer.GetAsync(url + "&cursor=" + Uri.EscapeDataString(cursor), Ct);
        next.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await OrderingTestData.JsonAsync(next, Ct)).GetProperty("items").EnumerateArray().Single().GetProperty("id").GetGuid().ShouldBe(second.Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/cancel")]
    [InlineData("/report")]
    [InlineData("/rating")]
    [InlineData("/reorder")]
    public async Task Each_order_route_conceals_orders_owned_by_another_customer(string suffix)
    {
        var data = await _data.CheckoutAsync(Ct);
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Placed, Now, Ct);
        using var other = await fx.SignedInAsync();
        var url = $"/v1/orders/{order.Id}{suffix}";

        using var ownerDetail = await data.Customer.GetAsync($"/v1/orders/{order.Id}", Ct);
        ownerDetail.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var response = suffix switch
        {
            "" or "/reorder" => await other.GetAsync(url, Ct),
            "/cancel" => await other.PostAsJsonAsync(url, new { reasonId = "mistake" }, Ct),
            "/report" => await other.PostAsJsonAsync(url, new { typeId = "missing", text = "Missing side" }, Ct),
            _ => await other.PostAsJsonAsync(url, new { restaurantStars = 5 }, Ct),
        };
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(OrderStatus.Placed)]
    [InlineData(OrderStatus.Preparing)]
    public async Task Cancellation_is_available_only_before_acceptance(OrderStatus status)
    {
        var data = await _data.CheckoutAsync(Ct);
        var order = await PersistedOrderTestData.SeedAsync(fx, data, status, Now, Ct);
        using var response = await data.Customer.PostAsJsonAsync($"/v1/orders/{order.Id}/cancel", new { reasonId = "mistake" }, Ct);
        if (status == OrderStatus.Preparing)
        {
            await OrderingTestData.ErrorAsync(response, HttpStatusCode.Conflict, "CANCEL_NOT_ALLOWED", Ct);
            return;
        }

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await OrderingTestData.JsonAsync(response, Ct);
        body.GetProperty("status").GetString().ShouldBe("CANCELED_BY_CUSTOMER");
        body.GetProperty("canCancel").GetBoolean().ShouldBeFalse();
        body.GetProperty("step").GetInt32().ShouldBe(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Reports_require_owned_photos_and_are_capped_at_three(bool ownPhoto)
    {
        var data = await _data.CheckoutAsync(Ct);
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Delivered, Now.AddMinutes(-2), Ct);
        using var other = await fx.SignedInAsync();
        var photo = await UploadAsync(ownPhoto ? data.Customer : other);
        var report = new { typeId = "missing", text = "Missing side", photoUploadIds = new[] { photo } };
        var url = $"/v1/orders/{order.Id}/report";
        using var response = await data.Customer.PostAsJsonAsync(url, report, Ct);
        if (!ownPhoto)
        {
            await OrderingTestData.ErrorAsync(response, HttpStatusCode.UnprocessableEntity, "UPLOAD_NOT_FOUND", Ct);
            return;
        }

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        for (var i = 1; i < 3; i++)
        {
            using var more = await data.Customer.PostAsJsonAsync(url, new { typeId = "wrong", text = $"Wrong item {i}" }, Ct);
            more.StatusCode.ShouldBe(HttpStatusCode.Created);
        }
        using var fourth = await data.Customer.PostAsJsonAsync(url, new { typeId = "other", text = "Fourth report" }, Ct);
        await OrderingTestData.ErrorAsync(fourth, HttpStatusCode.Conflict, "REPORT_LIMIT", Ct);
    }

    [Fact]
    public async Task Detail_exposes_the_option_snapshot_and_no_courier()
    {
        var data = await _data.CheckoutAsync(Ct);
        var option = new OrderOption(Dokoon.SharedKernel.Ids.New(), "Cheese", 15_000L);
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Delivered, Now.AddMinutes(-2), Ct, options: [option]);

        var detail = await DetailAsync(data.Customer, order.Id);

        detail.GetProperty("courier").ValueKind.ShouldBe(JsonValueKind.Null);
        detail.GetProperty("canRate").GetBoolean().ShouldBeTrue();
        var snapshot = detail.GetProperty("lines").EnumerateArray().Single()
            .GetProperty("options").EnumerateArray().Single();
        snapshot.GetProperty("id").GetGuid().ShouldBe(option.Id);
        snapshot.GetProperty("title").GetString().ShouldBe(option.Title);
        snapshot.GetProperty("priceDelta").GetInt64().ShouldBe(option.PriceDelta);
    }

    [Fact]
    public async Task Restaurant_and_courier_read_the_options_joined_with_a_persian_comma()
    {
        var data = await _data.CheckoutAsync(Ct);
        OrderOption[] options = [new(Dokoon.SharedKernel.Ids.New(), "Cheese", 15_000L), new(Dokoon.SharedKernel.Ids.New(), "Olive", 5_000L)];
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Preparing, Now.AddMinutes(-2), Ct, options: options);

        var restaurant = await data.Manager.GetFromJsonAsync<JsonElement>($"/v1/r/orders/{order.Id}", Ct);
        restaurant.GetProperty("items")[0].GetProperty("optionsText").GetString().ShouldBe("Cheese\u060C Olive");
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var dispatch = await scope.ServiceProvider.GetRequiredService<Dokoon.Modules.Ordering.Contracts.IOrderDispatchInfo>().GetAsync(order.Id, Ct);
        dispatch!.Lines.ShouldHaveSingleItem().OptionsText.ShouldBe("Cheese\u060C Olive");
    }

    [Fact]
    public async Task A_restaurant_session_cannot_list_customer_orders()
    {
        var data = await _data.CheckoutAsync(Ct);

        using var response = await data.Manager.GetAsync("/v1/orders?tab=active", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_delivered_order_can_be_rated_once_and_updates_the_catalog()
    {
        var data = await _data.CheckoutAsync(Ct);
        await _data.Catalog.UpdateAsync(data.Restaurant.Id, restaurant => restaurant.SetRating(3.0, 2), Ct);
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Delivered, Now.AddMinutes(-2), Ct);
        (await DetailAsync(data.Customer, order.Id)).GetProperty("canRate").GetBoolean().ShouldBeTrue();
        var url = $"/v1/orders/{order.Id}/rating";
        using var rating = await data.Customer.PostAsJsonAsync(url, new { restaurantStars = 5, courierStars = 1, text = "Great" }, Ct);
        rating.StatusCode.ShouldBe(HttpStatusCode.Created);
        var rated = await DetailAsync(data.Customer, order.Id);
        rated.GetProperty("canRate").GetBoolean().ShouldBeFalse();
        rated.GetProperty("courier").ValueKind.ShouldBe(JsonValueKind.Null);
        await using (var db = OrderingDbContext.Create(fx.AppConnection))
        {
            var ratingId = order.Id;
            (await db.Database.SqlQuery<long>($"SELECT count(*) AS \"Value\" FROM ordering.order_ratings WHERE order_id = {ratingId} AND courier_stars IS NULL")
                .SingleAsync(Ct)).ShouldBe(1);
        }
        using var repeated = await data.Customer.PostAsJsonAsync(url, new { restaurantStars = 2 }, Ct);
        await OrderingTestData.ErrorAsync(repeated, HttpStatusCode.Conflict, "ALREADY_RATED", Ct);

        var wait = TimeSpan.FromSeconds(15);
        var reviews = 0;
        var displayedRating = 0.0;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(wait);
        try
        {
            while (reviews < 3)
            {
                using var response = await data.Customer.GetAsync($"/v1/restaurants/{data.Restaurant.Id}", timeout.Token);
                response.StatusCode.ShouldBe(HttpStatusCode.OK);
                var restaurant = await OrderingTestData.JsonAsync(response, timeout.Token);
                reviews = restaurant.GetProperty("reviews").GetInt32();
                displayedRating = restaurant.GetProperty("rating").GetDouble();
                if (reviews < 3) await Task.Delay(TimeSpan.FromMilliseconds(100), timeout.Token);
            }
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !Ct.IsCancellationRequested)
        {
            // Report the last observed review count below.
        }

        reviews.ShouldBe(3, "the submitted rating should reach the public Catalog card within 15 seconds");
        displayedRating.ShouldBe(3.7, 0.0001, "the public Catalog card should display the average to one decimal place");
    }

    [Fact]
    public async Task Rating_before_delivery_returns_a_conflict()
    {
        var data = await _data.CheckoutAsync(Ct);
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Placed, Now, Ct);
        using var response = await data.Customer.PostAsJsonAsync($"/v1/orders/{order.Id}/rating", new { restaurantStars = 5 }, Ct);
        await OrderingTestData.ErrorAsync(response, HttpStatusCode.Conflict, "ORDER_NOT_DELIVERED", Ct);
    }

    [Fact]
    public async Task Reorder_prices_using_current_catalog_even_when_restaurant_is_closed()
    {
        var data = await _data.CheckoutAsync(Ct);
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Delivered, Now.AddMinutes(-2), Ct);
        await _data.Catalog.UpdateFoodAsync(data.FoodId, f => f.Update(new FoodDetails(f.Name, "Tasty", 120_000, f.CategoryId, null, true),
            null, null, Now).IsSuccess.ShouldBeTrue(), Ct);
        await _data.Catalog.UpdateAsync(data.Restaurant.Id, r => r.SetOpenSwitch(false), Ct);

        using var response = await data.Customer.GetAsync($"/v1/orders/{order.Id}/reorder", Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await OrderingTestData.JsonAsync(response, Ct)).GetProperty("lines")[0].GetProperty("unitPrice").GetInt64().ShouldBe(120_000);
    }

    [Fact]
    public async Task App_config_counts_only_the_callers_active_orders()
    {
        var data = await _data.CheckoutAsync(Ct);
        await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Preparing, Now, Ct);
        await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Rejected, Now, Ct);
        using var response = await data.Customer.GetAsync("/v1/app/config", Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await OrderingTestData.JsonAsync(response, Ct)).GetProperty("user").GetProperty("activeOrders").GetInt32().ShouldBe(1);
    }

    private static async Task<JsonElement> DetailAsync(HttpClient client, Guid id)
    {
        using var response = await client.GetAsync($"/v1/orders/{id}", Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await OrderingTestData.JsonAsync(response, Ct);
    }

    private static async Task<Guid> UploadAsync(HttpClient client)
    {
        using var body = new MultipartFormDataContent();
        var bytes = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "MediaFixtures", "small.png"), Ct);
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        body.Add(file, "file", "report.png");
        using var response = await client.PostAsync("/v1/uploads", body, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await OrderingTestData.JsonAsync(response, Ct)).GetProperty("id").GetGuid();
    }
}

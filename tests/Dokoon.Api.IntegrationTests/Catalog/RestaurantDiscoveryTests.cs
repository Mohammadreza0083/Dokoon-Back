using System.Globalization;
using System.Net;
using System.Text.Json;
using Dokoon.Modules.Catalog.Domain.Menu;

namespace Dokoon.Api.IntegrationTests.Catalog;

/// <summary>
/// E4 T3 (B-22): what customers and guests read. Every test seeds its own city
/// and queries with its center, so tests never see each other's restaurants.
/// </summary>
public sealed class RestaurantDiscoveryTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly CatalogTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Near(SeededCity c, string extra = "")
        => string.Create(CultureInfo.InvariantCulture, $"/v1/restaurants?lat={c.Center.Lat}&lng={c.Center.Lng}{extra}");

    private HttpClient? _customer;

    /// <summary>One signed-in customer per test for the authenticated discovery flow.</summary>
    private async Task<HttpClient> Customer() => _customer ??= await fx.SignedInAsync();

    private async Task<JsonElement> Get(string url, HttpClient? client = null)
    {
        var res = await (client ?? await Customer()).GetAsync(url, Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.OK, await res.Content.ReadAsStringAsync(Ct));
        return await CatalogTestData.Json(res, Ct);
    }

    private static string[] Ids(JsonElement page) => page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetString()!).ToArray();

    // ----- GET /restaurants

    [Fact]
    public async Task Restaurants_are_listed_for_a_signed_in_customer()
    {
        var city = await _data.CityAsync(Ct);
        var r = await _data.RestaurantAsync(city, Ct);

        Ids(await Get(Near(city))).ShouldBe([r.Id.ToString()]);
    }

    [Fact]
    public async Task Only_active_restaurants_are_listed()
    {
        var city = await _data.CityAsync(Ct);
        var active = await _data.RestaurantAsync(city, Ct, name: "Active");
        await _data.RestaurantAsync(city, Ct, name: "Pending", active: false);
        await _data.RestaurantAsync(city, Ct, name: "Suspended", configure: r => r.Suspend());
        await _data.RestaurantAsync(city, Ct, name: "Deleted", configure: r => r.Delete(DateTimeOffset.UtcNow));

        Ids(await Get(Near(city))).ShouldBe([active.Id.ToString()]);
    }

    [Fact]
    public async Task A_card_has_the_contract_fields_and_no_persian_text_from_the_server()
    {
        var city = await _data.CityAsync(Ct);
        await _data.RestaurantAsync(city, Ct, name: "Card Test", configure: r =>
        {
            r.SetRating(4.6, 120);
            r.UpdateSettings(true, true, 20, 35);
            r.SetCommercialTerms(15_000, 100_000);
        });

        var card = (await Get(Near(city))).GetProperty("items")[0];

        card.GetProperty("name").GetString().ShouldBe("Card Test");
        card.GetProperty("sub").GetString().ShouldBe("Grill");
        card.GetProperty("rating").GetDouble().ShouldBe(4.6);
        card.GetProperty("reviews").GetInt32().ShouldBe(120);
        card.GetProperty("etaMin").GetInt32().ShouldBe(20);
        card.GetProperty("etaMax").GetInt32().ShouldBe(35);
        card.GetProperty("fee").GetInt64().ShouldBe(15_000);
        card.GetProperty("minOrder").GetInt64().ShouldBe(100_000);
        card.GetProperty("open").GetBoolean().ShouldBeTrue();
        card.GetProperty("isFavorite").GetBoolean().ShouldBeFalse();
        card.GetProperty("distanceKm").GetDouble().ShouldBeInRange(0.5, 2.0);
        card.TryGetProperty("badge", out _).ShouldBeFalse();
        card.TryGetProperty("offer", out _).ShouldBeFalse();
        card.GetProperty("deliveryProvider").GetString().ShouldBe("LOGHMECHI");
        card.GetProperty("deliveryAvailable").GetBoolean().ShouldBeTrue();
        card.GetProperty("pickupAvailable").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Distance_has_one_decimal()
    {
        var city = await _data.CityAsync(Ct);
        await _data.RestaurantAsync(city, Ct);

        var km = (await Get(Near(city))).GetProperty("items")[0].GetProperty("distanceKm").GetDouble();

        Math.Round(km, 1).ShouldBe(km);
    }

    [Fact]
    public async Task A_closed_restaurant_says_when_it_opens_next_in_utc()
    {
        var city = await _data.CityAsync(Ct);
        await _data.RestaurantAsync(city, Ct, configure: r => r.SetSchedule(CatalogTestData.NeverToday()));

        var card = (await Get(Near(city))).GetProperty("items")[0];

        card.GetProperty("open").GetBoolean().ShouldBeFalse();
        var next = DateTimeOffset.Parse(card.GetProperty("opensNext").GetString()!, CultureInfo.InvariantCulture);
        next.Offset.ShouldBe(TimeSpan.Zero);
        next.ShouldBeGreaterThan(DateTimeOffset.UtcNow);
        next.ShouldBeLessThan(DateTimeOffset.UtcNow.AddDays(2));
    }

    [Fact]
    public async Task The_manual_switch_closes_a_restaurant_for_customers()
    {
        var city = await _data.CityAsync(Ct);
        await _data.RestaurantAsync(city, Ct, configure: r => r.SetOpenSwitch(false));

        (await Get(Near(city))).GetProperty("items")[0].GetProperty("open").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_point_outside_every_zone_is_out_of_zone()
    {
        var res = await (await Customer()).GetAsync("/v1/restaurants?lat=-89.5&lng=179.5", Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await CatalogTestData.Json(res, Ct)).GetProperty("code").GetString().ShouldBe("OUT_OF_ZONE");
    }

    [Fact]
    public async Task Restaurants_beyond_the_delivery_radius_or_in_another_city_are_not_listed()
    {
        var city = await _data.CityAsync(Ct);
        var other = await _data.CityAsync(Ct);
        var near = await _data.RestaurantAsync(city, Ct, name: "Near", dLat: 0.02, dLng: 0.02);
        await _data.RestaurantAsync(other, Ct, name: "Other city");

        // Customer at the south-west corner; a restaurant at the north-east corner is about 14 km away.
        var far = await _data.RestaurantAsync(city, Ct, name: "Far", dLat: 0.1, dLng: 0.1);
        var corner = city.At(0.001, 0.001);

        var ids = Ids(await Get(string.Create(CultureInfo.InvariantCulture, $"/v1/restaurants?lat={corner.Lat}&lng={corner.Lng}")));

        ids.ShouldNotContain(far.Id.ToString());
        ids.ShouldContain(near.Id.ToString());
        ids.Length.ShouldBe(1);
    }

    [Theory]
    [InlineData("rating")]
    [InlineData("eta")]
    [InlineData("fee")]
    [InlineData("distance")]
    [InlineData("recommended")]
    public async Task Each_sort_orders_the_list(string sort)
    {
        var city = await _data.CityAsync(Ct);
        var a = await _data.RestaurantAsync(city, Ct, name: "Cafe A", dLat: 0.050, dLng: 0.051, configure: r => { r.SetRating(3.0, 5); r.UpdateSettings(true, true, 40, 50); r.SetCommercialTerms(30_000, 0); });
        var b = await _data.RestaurantAsync(city, Ct, name: "Cafe B", dLat: 0.050, dLng: 0.070, configure: r => { r.SetRating(4.8, 5); r.UpdateSettings(true, true, 10, 20); r.SetCommercialTerms(10_000, 0); });
        var c = await _data.RestaurantAsync(city, Ct, name: "Cafe C", dLat: 0.050, dLng: 0.090, configure: r => { r.SetRating(4.0, 5); r.UpdateSettings(true, true, 25, 30); r.SetCommercialTerms(20_000, 0); });

        var expected = sort switch
        {
            "rating" or "recommended" => new[] { b, c, a },
            "eta" => [b, c, a],
            "fee" => [b, c, a],
            _ => [a, b, c],
        };

        Ids(await Get(Near(city, "&sort=" + sort))).ShouldBe(expected.Select(r => r.Id.ToString()).ToArray());
    }

    [Fact]
    public async Task Sorting_by_distance_needs_a_location()
    {
        var res = await (await Customer()).GetAsync("/v1/restaurants?sort=distance", Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task An_unknown_sort_is_422()
        => (await (await Customer()).GetAsync("/v1/restaurants?sort=price", Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

    [Theory]
    [InlineData("rating")]
    [InlineData("distance")]
    public async Task Pages_cover_every_restaurant_once(string sort)
    {
        var city = await _data.CityAsync(Ct);
        var seeded = new List<string>();
        for (var i = 0; i < 7; i++)
        {
            var rating = i % 3; // ties on purpose: the id breaks them
            seeded.Add((await _data.RestaurantAsync(city, Ct, name: "P" + i, dLat: 0.05, dLng: 0.05 + i * 0.002, configure: r => r.SetRating(rating, 1))).Id.ToString());
        }

        var seen = new List<string>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var page = await Get(Near(city, $"&sort={sort}&limit=3" + (cursor is null ? string.Empty : "&cursor=" + Uri.EscapeDataString(cursor))));
            seen.AddRange(Ids(page));
            cursor = page.GetProperty("nextCursor").ValueKind == JsonValueKind.Null ? null : page.GetProperty("nextCursor").GetString();
            pages++;
        }
        while (cursor is not null && pages < 10);

        pages.ShouldBe(3);
        seen.ShouldBe(seeded, ignoreOrder: true);
        seen.Distinct().Count().ShouldBe(7);
    }

    [Fact]
    public async Task A_cursor_of_another_sort_or_a_tampered_cursor_is_400()
    {
        var city = await _data.CityAsync(Ct);
        for (var i = 0; i < 3; i++) await _data.RestaurantAsync(city, Ct, name: "P" + i);
        var cursor = (await Get(Near(city, "&sort=rating&limit=1"))).GetProperty("nextCursor").GetString()!;

        (await (await Customer()).GetAsync(Near(city, "&sort=fee&limit=1&cursor=" + Uri.EscapeDataString(cursor)), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await (await Customer()).GetAsync(Near(city, "&sort=rating&limit=1&cursor=garbage"), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    public async Task A_limit_outside_one_to_fifty_is_422(int limit)
        => (await (await Customer()).GetAsync($"/v1/restaurants?limit={limit}", Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

    [Fact]
    public async Task Open_now_keeps_only_open_restaurants()
    {
        var city = await _data.CityAsync(Ct);
        var open = await _data.RestaurantAsync(city, Ct, name: "Open");
        await _data.RestaurantAsync(city, Ct, name: "Closed", configure: r => r.SetSchedule(CatalogTestData.NeverToday()));

        Ids(await Get(Near(city, "&openNow=true"))).ShouldBe([open.Id.ToString()]);
    }

    [Fact]
    public async Task A_restaurant_with_discounted_foods_shows_its_highest_percent_as_a_badge()
    {
        var city = await _data.CityAsync(Ct);
        var deal = await _data.RestaurantAsync(city, Ct, name: "Deal");
        var plain = await _data.RestaurantAsync(city, Ct, name: "Plain");
        var category = await _data.CategoryAsync(deal.Id, "Main", 1, Ct);
        await _data.FoodAsync(deal.Id, category.Id, "Kebab", 200_000, Ct, discount: new DiscountInput(180_000, DiscountLabel.Special, null));
        await _data.FoodAsync(deal.Id, category.Id, "Stew", 320_000, Ct, discount: new DiscountInput(235_000, DiscountLabel.Festival, null));
        var ending = await _data.FoodAsync(deal.Id, category.Id, "Ended", 100_000, Ct,
            discount: new DiscountInput(20_000, DiscountLabel.Special, DateTimeOffset.UtcNow.AddSeconds(2)));
        var removed = await _data.FoodAsync(deal.Id, category.Id, "Removed", 100_000, Ct, discount: new DiscountInput(20_000, DiscountLabel.Special, null));
        await _data.UpdateFoodAsync(removed.Id, f => f.Delete(DateTimeOffset.UtcNow), Ct);
        await Task.Delay(ending.Discount!.EndsAt!.Value - DateTimeOffset.UtcNow + TimeSpan.FromSeconds(1), Ct);

        // 320,000 to 235,000 is 26.56 percent, rounded down like the panel does.
        var cards = (await Get(Near(city))).GetProperty("items").EnumerateArray().ToDictionary(c => c.GetProperty("name").GetString()!);
        cards["Deal"].GetProperty("badge").GetProperty("text").GetString().ShouldBe("\u062A\u0627 \u06F2\u06F6\u066A \u062A\u062E\u0641\u06CC\u0641");
        cards["Deal"].GetProperty("badge").GetProperty("tone").GetString().ShouldBe("red");
        cards["Plain"].TryGetProperty("badge", out _).ShouldBeFalse();
        (await Get($"/v1/restaurants/{deal.Id}")).GetProperty("badge").GetProperty("tone").GetString().ShouldBe("red");
    }

    [Fact]
    public async Task Has_discount_keeps_restaurants_with_an_active_food_discount()
    {
        var city = await _data.CityAsync(Ct);
        var with = await _data.RestaurantAsync(city, Ct, name: "With");
        var expired = await _data.RestaurantAsync(city, Ct, name: "Expired");
        await _data.RestaurantAsync(city, Ct, name: "Without");
        var cat = await _data.CategoryAsync(with.Id, "Main", 1, Ct);
        await _data.FoodAsync(with.Id, cat.Id, "Kebab", 200_000, Ct, discount: new DiscountInput(150_000, DiscountLabel.Special, null));
        var cat2 = await _data.CategoryAsync(expired.Id, "Main", 1, Ct);
        await _data.FoodAsync(expired.Id, cat2.Id, "Kebab", 200_000, Ct, discount: new DiscountInput(150_000, DiscountLabel.Festival, DateTimeOffset.UtcNow.AddSeconds(2)));
        await Task.Delay(TimeSpan.FromSeconds(3), Ct); // the expired one ends while stored

        Ids(await Get(Near(city, "&hasDiscount=true"))).ShouldBe([with.Id.ToString()]);
    }

    [Fact]
    public async Task Min_rating_category_and_tags_filter_together()
    {
        var city = await _data.CityAsync(Ct);
        var pizza = await _data.CuisineAsync("pizza", "Pizza", 1, Ct);
        var hit = await _data.RestaurantAsync(city, Ct, name: "Hit", configure: r => { r.SetRating(4.5, 10); r.SetCuisines([pizza.Id]); r.SetTags(["halal", "family"]); });
        await _data.RestaurantAsync(city, Ct, name: "Low", configure: r => { r.SetRating(3.5, 10); r.SetCuisines([pizza.Id]); r.SetTags(["halal", "family"]); });
        await _data.RestaurantAsync(city, Ct, name: "Other cuisine", configure: r => { r.SetRating(4.9, 10); r.SetTags(["halal", "family"]); });
        await _data.RestaurantAsync(city, Ct, name: "One tag", configure: r => { r.SetRating(4.9, 10); r.SetCuisines([pizza.Id]); r.SetTags(["halal"]); });

        Ids(await Get(Near(city, $"&minRating=4&category={pizza.Id}&tags=halal&tags=family"))).ShouldBe([hit.Id.ToString()]);
    }

    [Fact]
    public async Task Text_search_reads_the_name_the_subtitle_and_live_dish_names_and_keeps_paging()
    {
        var city = await _data.CityAsync(Ct);
        var word = "zq" + Guid.NewGuid().ToString("N")[..10];
        var byName = await _data.RestaurantAsync(city, Ct, name: "House " + word, configure: r => r.SetRating(4.8, 10));
        var byDish = await _data.RestaurantAsync(city, Ct, name: "Dish", configure: r => r.SetRating(4.5, 10));
        var removed = await _data.RestaurantAsync(city, Ct, name: "Removed dish");
        foreach (var (restaurant, live) in new[] { (byDish, true), (removed, false) })
        {
            var category = await _data.CategoryAsync(restaurant.Id, "Main", 1, Ct);
            var food = await _data.FoodAsync(restaurant.Id, category.Id, "Kebab " + word, 100_000, Ct);
            if (!live) await _data.UpdateFoodAsync(food.Id, f => f.Delete(DateTimeOffset.UtcNow), Ct);
        }

        Ids(await Get(Near(city, $"&q={word.ToUpperInvariant()}"))).ShouldBe([byName.Id.ToString(), byDish.Id.ToString()]);
        Ids(await Get(Near(city, "&q=grill"))).Length.ShouldBe(3);
        Ids(await Get(Near(city, "&q=%20%20"))).Length.ShouldBe(3);
        Ids(await Get(Near(city, "&q=nothing" + Guid.NewGuid().ToString("N")))).ShouldBeEmpty();
        var first = await Get(Near(city, $"&limit=1&q={word}"));
        Ids(first).ShouldBe([byName.Id.ToString()]);
        var next = Uri.EscapeDataString(first.GetProperty("nextCursor").GetString()!);
        Ids(await Get(Near(city, $"&limit=1&q={word}&cursor={next}"))).ShouldBe([byDish.Id.ToString()]);
    }

    [Fact]
    public async Task Text_search_longer_than_80_characters_is_422()
        => (await (await Customer()).GetAsync("/v1/restaurants?q=" + new string('a', 81), Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

    [Theory]
    [InlineData("&minRating=6")]
    [InlineData("&minRating=-1")]
    [InlineData("&tags=a&tags=b&tags=c&tags=d&tags=e&tags=f")]
    [InlineData("&lat=35.7")]
    public async Task Invalid_filters_are_422(string query)
        => (await (await Customer()).GetAsync("/v1/restaurants?x=1" + query, Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

    [Theory]
    [InlineData("list")]
    [InlineData("restaurant")]
    [InlineData("menu")]
    [InlineData("food")]
    public async Task Discovery_is_available_without_a_customer_session(string route)
    {
        var city = await _data.CityAsync(Ct);
        var restaurant = await _data.RestaurantAsync(city, Ct);
        var category = await _data.CategoryAsync(restaurant.Id, "Main", 1, Ct);
        var food = await _data.FoodAsync(restaurant.Id, category.Id, "Kebab", 250_000, Ct);
        var url = route switch
        {
            "list" => Near(city),
            "restaurant" => $"/v1/restaurants/{restaurant.Id}",
            "menu" => $"/v1/restaurants/{restaurant.Id}/menu",
            _ => $"/v1/foods/{food.Id}",
        };
        (await fx.Api.Client().GetAsync(url, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await (await fx.SignedInAsync("restaurant")).GetAsync(url, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ----- GET /restaurants/{id}

    [Fact]
    public async Task A_restaurant_page_has_its_details()
    {
        var city = await _data.CityAsync(Ct);
        var r = await _data.RestaurantAsync(city, Ct, name: "Detail", configure: x => x.UpdateSettings(false, false, 20, 30));
        var cat = await _data.CategoryAsync(r.Id, "Main", 1, Ct);
        await _data.FoodAsync(r.Id, cat.Id, "Kebab", 200_000, Ct);

        var body = await Get($"/v1/restaurants/{r.Id}");

        body.GetProperty("id").GetString().ShouldBe(r.Id.ToString());
        body.GetProperty("address").GetString().ShouldBe("Test street number 12");
        body.GetProperty("location").GetProperty("lat").GetDouble().ShouldBe(r.Lat, 1e-9);
        body.GetProperty("location").GetProperty("lng").GetDouble().ShouldBe(r.Lng, 1e-9);
        body.GetProperty("phone").GetString().ShouldBe("02100000000");
        body.GetProperty("hours").GetString().ShouldBe("00:00-23:59");
        body.GetProperty("allowCash").GetBoolean().ShouldBeFalse();
        body.GetProperty("allowExtras").GetBoolean().ShouldBeFalse();
        body.GetProperty("hasMenu").GetBoolean().ShouldBeTrue();
        body.TryGetProperty("distanceKm", out _).ShouldBeFalse(); // no location given
    }

    [Fact]
    public async Task A_restaurant_without_foods_has_no_menu()
    {
        var city = await _data.CityAsync(Ct);
        var r = await _data.RestaurantAsync(city, Ct);

        (await Get($"/v1/restaurants/{r.Id}")).GetProperty("hasMenu").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Hidden_unknown_or_malformed_restaurants_are_404()
    {
        var city = await _data.CityAsync(Ct);
        var pending = await _data.RestaurantAsync(city, Ct, active: false);
        var suspended = await _data.RestaurantAsync(city, Ct, configure: r => r.Suspend());

        foreach (var id in new[] { pending.Id.ToString(), suspended.Id.ToString(), Guid.NewGuid().ToString(), "not-a-guid" })
        {
            (await (await Customer()).GetAsync($"/v1/restaurants/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound, id);
        }
    }

    // ----- GET /restaurants/{id}/menu and /foods/{id}

    private static OptionGroupInput Size() => new(null, "Size", true, 1, [new OptionItemInput(null, "Small", 0), new OptionItemInput(null, "Large", 0)]);

    private static OptionGroupInput Extras() => new(null, "Extras", false, 2, [new OptionItemInput(null, "Cheese", 20_000), new OptionItemInput(null, "Sauce", 0)]);

    [Fact]
    public async Task The_menu_lists_categories_in_order_without_empty_or_deleted_items()
    {
        var city = await _data.CityAsync(Ct);
        var r = await _data.RestaurantAsync(city, Ct);
        var drinks = await _data.CategoryAsync(r.Id, "Drinks", 2, Ct);
        var mains = await _data.CategoryAsync(r.Id, "Mains", 1, Ct);
        await _data.CategoryAsync(r.Id, "Empty", 3, Ct);
        await _data.FoodAsync(r.Id, drinks.Id, "Cola", 40_000, Ct);
        await _data.FoodAsync(r.Id, mains.Id, "Kebab", 250_000, Ct);
        await _data.FoodAsync(r.Id, mains.Id, "Sold out", 250_000, Ct, available: false);
        var gone = await _data.FoodAsync(r.Id, mains.Id, "Gone", 250_000, Ct);
        await _data.UpdateFoodAsync(gone.Id, f => f.Delete(DateTimeOffset.UtcNow), Ct);

        var menu = (await Get($"/v1/restaurants/{r.Id}/menu")).EnumerateArray().ToArray();

        menu.Select(c => c.GetProperty("title").GetString()).ShouldBe(["Mains", "Drinks"]);
        var mainFoods = menu[0].GetProperty("foods").EnumerateArray().ToArray();
        mainFoods.Select(f => f.GetProperty("title").GetString()).ShouldBe(["Kebab", "Sold out"], ignoreOrder: true);
        mainFoods.Single(f => f.GetProperty("title").GetString() == "Sold out").GetProperty("available").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_discounted_food_shows_the_discount_price_and_the_base_as_old_price()
    {
        var city = await _data.CityAsync(Ct);
        var r = await _data.RestaurantAsync(city, Ct);
        var cat = await _data.CategoryAsync(r.Id, "Mains", 1, Ct);
        var food = await _data.FoodAsync(r.Id, cat.Id, "Kebab", 200_000, Ct, discount: new DiscountInput(150_000, DiscountLabel.Special, null));
        var plain = await _data.FoodAsync(r.Id, cat.Id, "Rice", 50_000, Ct);

        var body = await Get($"/v1/foods/{food.Id}");
        var discount = body.GetProperty("discount");
        discount.GetProperty("percent").GetInt32().ShouldBe(25);
        discount.GetProperty("label").GetString().ShouldBe("special");
        discount.GetProperty("endsAt").ValueKind.ShouldBe(JsonValueKind.Null);
        body.GetProperty("price").GetInt64().ShouldBe(150_000);
        body.GetProperty("oldPrice").GetInt64().ShouldBe(200_000);
        body.GetProperty("restaurantId").GetString().ShouldBe(r.Id.ToString());
        body.GetProperty("title").GetString().ShouldBe("Kebab");
        body.GetProperty("desc").GetString().ShouldBe("Tasty");

        var rice = await Get($"/v1/foods/{plain.Id}");
        rice.GetProperty("price").GetInt64().ShouldBe(50_000);
        rice.GetProperty("oldPrice").ValueKind.ShouldBe(JsonValueKind.Null);
        rice.GetProperty("discount").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Option_groups_have_min_max_and_is_extra()
    {
        var city = await _data.CityAsync(Ct);
        var r = await _data.RestaurantAsync(city, Ct);
        var cat = await _data.CategoryAsync(r.Id, "Mains", 1, Ct);
        var food = await _data.FoodAsync(r.Id, cat.Id, "Pizza", 300_000, Ct, groups: [Size(), Extras()]);

        var groups = (await Get($"/v1/foods/{food.Id}")).GetProperty("optionGroups").EnumerateArray().ToArray();

        var size = groups.Single(g => g.GetProperty("title").GetString() == "Size");
        (size.GetProperty("required").GetBoolean(), size.GetProperty("min").GetInt32(), size.GetProperty("max").GetInt32(), size.GetProperty("isExtra").GetBoolean())
            .ShouldBe((true, 1, 1, false));
        var extras = groups.Single(g => g.GetProperty("title").GetString() == "Extras");
        (extras.GetProperty("min").GetInt32(), extras.GetProperty("isExtra").GetBoolean()).ShouldBe((0, true));
        extras.GetProperty("options").EnumerateArray().Single(o => o.GetProperty("title").GetString() == "Cheese").GetProperty("priceDelta").GetInt64().ShouldBe(20_000);
    }

    [Fact]
    public async Task Extra_groups_are_hidden_when_the_restaurant_does_not_allow_extras()
    {
        var city = await _data.CityAsync(Ct);
        var r = await _data.RestaurantAsync(city, Ct, configure: x => x.UpdateSettings(true, false, 30, 45));
        var cat = await _data.CategoryAsync(r.Id, "Mains", 1, Ct);
        var food = await _data.FoodAsync(r.Id, cat.Id, "Pizza", 300_000, Ct, groups: [Size(), Extras()]);

        var titles = (await Get($"/v1/foods/{food.Id}")).GetProperty("optionGroups").EnumerateArray().Select(g => g.GetProperty("title").GetString()).ToArray();
        var menuTitles = (await Get($"/v1/restaurants/{r.Id}/menu"))[0].GetProperty("foods")[0].GetProperty("optionGroups").EnumerateArray().Select(g => g.GetProperty("title").GetString()).ToArray();

        titles.ShouldBe(["Size"]);
        menuTitles.ShouldBe(["Size"]);
    }

    [Fact]
    public async Task A_deleted_food_or_a_food_of_a_hidden_restaurant_is_404()
    {
        var city = await _data.CityAsync(Ct);
        var r = await _data.RestaurantAsync(city, Ct);
        var cat = await _data.CategoryAsync(r.Id, "Mains", 1, Ct);
        var deleted = await _data.FoodAsync(r.Id, cat.Id, "Gone", 10_000, Ct);
        var hidden = await _data.FoodAsync(r.Id, cat.Id, "Hidden", 10_000, Ct);
        await _data.UpdateFoodAsync(deleted.Id, f => f.Delete(DateTimeOffset.UtcNow), Ct);

        (await (await Customer()).GetAsync($"/v1/foods/{deleted.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        await _data.UpdateAsync(r.Id, x => x.Suspend(), Ct);
        (await (await Customer()).GetAsync($"/v1/foods/{hidden.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await (await Customer()).GetAsync($"/v1/restaurants/{r.Id}/menu", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}

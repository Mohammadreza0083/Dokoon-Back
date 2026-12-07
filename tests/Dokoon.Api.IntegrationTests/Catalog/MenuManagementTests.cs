using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Modules.Catalog.Domain.Menu;
using Dokoon.Modules.Catalog.Infrastructure.Persistence;
using Dokoon.SharedKernel;

namespace Dokoon.Api.IntegrationTests.Catalog;

/// <summary>
/// E4 T5 (B-24, B-25): the restaurant panel's categories and foods, including option groups and the
/// per-food discount. Every id is scoped to the token's restaurant: another restaurant's id is 404.
/// </summary>
public sealed class MenuManagementTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly CatalogTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<JsonElement> Expect(Task<HttpResponseMessage> call, HttpStatusCode status)
    {
        var res = await call;
        res.StatusCode.ShouldBe(status, await res.Content.ReadAsStringAsync(Ct));
        return res.Content.Headers.ContentLength == 0 ? default : await CatalogTestData.Json(res, Ct);
    }

    private static async Task ExpectCode(Task<HttpResponseMessage> call, HttpStatusCode status, string code)
        => (await Expect(call, status)).GetProperty("code").GetString().ShouldBe(code);

    private static object FoodBody(Guid categoryId, string name = "Kebab", long price = 250_000, object? discount = null, object[]? groups = null, bool available = true)
        => new { name, description = "Grilled", price, categoryId, art = "kebab", available, discount, groups };

    private static object SizeGroup(string? id = null, string? optionId = null)
        => new { id, title = "Size", required = true, max = 1, options = new object[] { new { id = optionId, name = "Small", price = 0 }, new { name = "Large", price = 40_000 } } };

    private async Task<(HttpClient Client, Guid RestaurantId, Guid CategoryId)> MenuAsync()
    {
        var city = await _data.CityAsync(Ct);
        var (client, r) = await _data.ManagerAsync(city, Ct);
        var category = await _data.CategoryAsync(r.Id, "Main", 1, Ct);
        return (client, r.Id, category.Id);
    }

    public static TheoryData<string, string> Routes => new()
    {
        { "GET", "/v1/r/menu" }, { "POST", "/v1/r/categories" }, { "PATCH", "/v1/r/categories/" + Guid.Empty },
        { "DELETE", "/v1/r/categories/" + Guid.Empty }, { "POST", "/v1/r/foods" }, { "PUT", "/v1/r/foods/" + Guid.Empty },
        { "PATCH", "/v1/r/foods/" + Guid.Empty }, { "DELETE", "/v1/r/foods/" + Guid.Empty },
    };

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Menu_routes_need_a_restaurant_session(string method, string path)
    {
        HttpRequestMessage Call() => new(new HttpMethod(method), path) { Content = method is "GET" or "DELETE" ? null : JsonContent.Create(new { }) };

        (await fx.Api.Client().SendAsync(Call(), Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await (await fx.SignedInAsync()).SendAsync(Call(), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // ----- /r/menu

    [Fact]
    public async Task The_panel_menu_lists_categories_by_sort_and_every_live_food_including_unavailable_ones()
    {
        var (client, rid, main) = await MenuAsync();
        var drinks = await _data.CategoryAsync(rid, "Drinks", 0, Ct);
        await _data.FoodAsync(rid, main, "Kebab", 250_000, Ct);
        await _data.FoodAsync(rid, drinks.Id, "Doogh", 30_000, Ct, available: false);
        var gone = await _data.FoodAsync(rid, main, "Gone", 10_000, Ct);
        await _data.UpdateFoodAsync(gone.Id, f => f.Delete(DateTimeOffset.UtcNow), Ct);

        var menu = await Expect(client.GetAsync("/v1/r/menu", Ct), HttpStatusCode.OK);

        menu.GetProperty("categories").EnumerateArray().Select(c => c.GetProperty("label").GetString()).ShouldBe(["Drinks", "Main"]);
        var foods = menu.GetProperty("foods").EnumerateArray().ToArray();
        foods.Select(f => f.GetProperty("name").GetString()).ShouldBe(["Doogh", "Kebab"], ignoreOrder: true);
        foods.Single(f => f.GetProperty("name").GetString() == "Doogh").GetProperty("available").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task The_panel_menu_shows_only_the_own_restaurant()
    {
        var (a, ra, ca) = await MenuAsync();
        var (_, rb, cb) = await MenuAsync();
        await _data.FoodAsync(ra, ca, "Mine", 10_000, Ct);
        await _data.FoodAsync(rb, cb, "Theirs", 10_000, Ct);

        var menu = await Expect(a.GetAsync("/v1/r/menu", Ct), HttpStatusCode.OK);

        menu.GetProperty("foods").EnumerateArray().Select(f => f.GetProperty("name").GetString()).ShouldBe(["Mine"]);
        menu.GetProperty("categories").GetArrayLength().ShouldBe(1);
    }

    // ----- categories

    [Fact]
    public async Task A_new_category_is_201_and_goes_last()
    {
        var (client, _, _) = await MenuAsync();

        var c = await Expect(client.PostAsJsonAsync("/v1/r/categories", new { label = "  Desserts " }, Ct), HttpStatusCode.Created);

        c.GetProperty("label").GetString().ShouldBe("Desserts");
        c.GetProperty("sort").GetInt32().ShouldBe(2);
        Guid.TryParse(c.GetProperty("id").GetString(), out _).ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task An_empty_category_label_is_422(string label)
    {
        var (client, _, _) = await MenuAsync();

        (await client.PostAsJsonAsync("/v1/r/categories", new { label }, Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task The_51st_category_is_menu_limit_reached()
    {
        var (client, rid, _) = await MenuAsync();
        await using (var context = CatalogDbContext.Create(fx.AppConnection))
        {
            for (var i = 2; i <= MenuCategory.MaxPerRestaurant; i++)
                context.Categories.Add(MenuCategory.Create(rid, "C" + i, i, DateTimeOffset.UtcNow).Value);
            await context.SaveChangesAsync(Ct);
        }

        await ExpectCode(client.PostAsJsonAsync("/v1/r/categories", new { label = "One too many" }, Ct), HttpStatusCode.UnprocessableEntity, "MENU_LIMIT_REACHED");
    }

    [Fact]
    public async Task A_category_can_be_renamed()
    {
        var (client, _, main) = await MenuAsync();

        await Expect(client.PatchAsJsonAsync($"/v1/r/categories/{main}", new { label = "Mains" }, Ct), HttpStatusCode.OK);

        (await Expect(client.GetAsync("/v1/r/menu", Ct), HttpStatusCode.OK)).GetProperty("categories")[0].GetProperty("label").GetString().ShouldBe("Mains");
    }

    [Fact]
    public async Task An_empty_category_can_be_deleted()
    {
        var (client, _, main) = await MenuAsync();

        await Expect(client.DeleteAsync($"/v1/r/categories/{main}", Ct), HttpStatusCode.NoContent);

        (await Expect(client.GetAsync("/v1/r/menu", Ct), HttpStatusCode.OK)).GetProperty("categories").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task A_category_with_live_foods_is_409_category_not_empty()
    {
        var (client, rid, main) = await MenuAsync();
        await _data.FoodAsync(rid, main, "Kebab", 250_000, Ct);

        await ExpectCode(client.DeleteAsync($"/v1/r/categories/{main}", Ct), HttpStatusCode.Conflict, "CATEGORY_NOT_EMPTY");
    }

    [Fact]
    public async Task A_category_with_only_deleted_foods_can_be_deleted()
    {
        var (client, rid, main) = await MenuAsync();
        var f = await _data.FoodAsync(rid, main, "Kebab", 250_000, Ct);
        await _data.UpdateFoodAsync(f.Id, x => x.Delete(DateTimeOffset.UtcNow), Ct);

        await Expect(client.DeleteAsync($"/v1/r/categories/{main}", Ct), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Another_restaurants_category_is_404()
    {
        var (a, _, _) = await MenuAsync();
        var (_, _, theirs) = await MenuAsync();

        (await a.PatchAsJsonAsync($"/v1/r/categories/{theirs}", new { label = "Hacked" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await a.DeleteAsync($"/v1/r/categories/{theirs}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // ----- foods

    [Fact]
    public async Task A_new_food_is_201_with_server_ids_for_its_groups()
    {
        var (client, _, main) = await MenuAsync();
        var foreign = Ids.New().ToString();

        var food = await Expect(client.PostAsJsonAsync("/v1/r/foods", FoodBody(main, groups: [SizeGroup(foreign, foreign)]), Ct), HttpStatusCode.Created);

        food.GetProperty("name").GetString().ShouldBe("Kebab");
        food.GetProperty("price").GetInt64().ShouldBe(250_000);
        food.GetProperty("categoryId").GetString().ShouldBe(main.ToString());
        food.GetProperty("available").GetBoolean().ShouldBeTrue();
        var group = food.GetProperty("groups")[0];
        group.GetProperty("id").GetString().ShouldNotBe(foreign);
        group.GetProperty("options")[0].GetProperty("id").GetString().ShouldNotBe(foreign);
        food.TryGetProperty("oldPrice", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task A_food_in_another_restaurants_category_is_422_category_unknown()
    {
        var (a, _, _) = await MenuAsync();
        var (_, _, theirs) = await MenuAsync();

        await ExpectCode(a.PostAsJsonAsync("/v1/r/foods", FoodBody(theirs), Ct), HttpStatusCode.UnprocessableEntity, "CATEGORY_UNKNOWN");
    }

    [Fact]
    public async Task A_food_in_an_unknown_category_is_422_category_unknown()
    {
        var (client, _, _) = await MenuAsync();

        await ExpectCode(client.PostAsJsonAsync("/v1/r/foods", FoodBody(Ids.New()), Ct), HttpStatusCode.UnprocessableEntity, "CATEGORY_UNKNOWN");
    }

    public static TheoryData<string> InvalidFoods => new()
    {
        """{"name":"K","price":1000}""",
        """{"name":"Kebab","price":0}""",
        """{"name":"Kebab","price":100000001}""",
        """{"price":1000}""",
        """{"name":"Kebab"}""",
    };

    [Theory]
    [MemberData(nameof(InvalidFoods))]
    public async Task Invalid_foods_are_422(string json)
    {
        var (client, _, main) = await MenuAsync();
        var body = JsonSerializer.Deserialize<Dictionary<string, object>>(json)!;
        body["categoryId"] = main;

        (await client.PostAsJsonAsync("/v1/r/foods", body, Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task An_invalid_group_is_422()
    {
        var (client, _, main) = await MenuAsync();
        var bad = new { title = "Size", required = true, max = 3, options = new object[] { new { name = "Small", price = 0 } } };

        (await client.PostAsJsonAsync("/v1/r/foods", FoodBody(main, groups: [bad]), Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task The_501st_live_food_is_menu_limit_reached()
    {
        var (client, rid, main) = await MenuAsync();
        await using (var context = CatalogDbContext.Create(fx.AppConnection))
        {
            for (var i = 0; i < Food.MaxPerRestaurant; i++)
                context.Foods.Add(Food.Create(rid, new FoodDetails("Food " + i, null, 1_000, main, null, true), null, null, DateTimeOffset.UtcNow).Value);
            await context.SaveChangesAsync(Ct);
        }

        await ExpectCode(client.PostAsJsonAsync("/v1/r/foods", FoodBody(main), Ct), HttpStatusCode.UnprocessableEntity, "MENU_LIMIT_REACHED");
    }

    [Fact]
    public async Task Groups_are_ignored_when_extras_are_off()
    {
        var city = await _data.CityAsync(Ct);
        var (client, r) = await _data.ManagerAsync(city, Ct, x => x.UpdateSettings(true, false, 30, 45));
        var main = (await _data.CategoryAsync(r.Id, "Main", 1, Ct)).Id;
        var existing = await _data.FoodAsync(r.Id, main, "Kebab", 250_000, Ct,
            groups: [new OptionGroupInput(null, "Size", true, 1, [new OptionItemInput(null, "Small", 0), new OptionItemInput(null, "Large", 40_000)])]);

        var created = await Expect(client.PostAsJsonAsync("/v1/r/foods", FoodBody(main, name: "Pizza", groups: [SizeGroup()]), Ct), HttpStatusCode.Created);
        var updated = await Expect(client.PutAsJsonAsync($"/v1/r/foods/{existing.Id}", FoodBody(main, groups: []), Ct), HttpStatusCode.OK);

        created.GetProperty("groups").GetArrayLength().ShouldBe(0);
        updated.GetProperty("groups").GetArrayLength().ShouldBe(1);
        updated.GetProperty("groups")[0].GetProperty("id").GetString().ShouldBe(existing.Groups[0].Id.ToString());
    }

    [Fact]
    public async Task Put_replaces_a_food_and_keeps_known_group_ids()
    {
        var (client, _, main) = await MenuAsync();
        var created = await Expect(client.PostAsJsonAsync("/v1/r/foods", FoodBody(main, groups: [SizeGroup()]), Ct), HttpStatusCode.Created);
        var id = created.GetProperty("id").GetString();
        var groupId = created.GetProperty("groups")[0].GetProperty("id").GetString();
        var smallId = created.GetProperty("groups")[0].GetProperty("options")[0].GetProperty("id").GetString();

        var updated = await Expect(client.PutAsJsonAsync($"/v1/r/foods/{id}", FoodBody(main, name: "Kebab XL", price: 300_000, groups: [SizeGroup(groupId, smallId)]), Ct), HttpStatusCode.OK);

        updated.GetProperty("name").GetString().ShouldBe("Kebab XL");
        updated.GetProperty("price").GetInt64().ShouldBe(300_000);
        updated.GetProperty("groups")[0].GetProperty("id").GetString().ShouldBe(groupId);
        updated.GetProperty("groups")[0].GetProperty("options")[0].GetProperty("id").GetString().ShouldBe(smallId);
    }

    [Fact]
    public async Task Patch_toggles_availability()
    {
        var (client, rid, main) = await MenuAsync();
        var f = await _data.FoodAsync(rid, main, "Kebab", 250_000, Ct);

        await Expect(client.PatchAsJsonAsync($"/v1/r/foods/{f.Id}", new { available = false }, Ct), HttpStatusCode.OK);

        var food = (await Expect(client.GetAsync("/v1/r/menu", Ct), HttpStatusCode.OK)).GetProperty("foods")[0];
        food.GetProperty("available").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Delete_is_soft_204_and_hides_the_food_everywhere()
    {
        var (client, rid, main) = await MenuAsync();
        var f = await _data.FoodAsync(rid, main, "Kebab", 250_000, Ct);

        await Expect(client.DeleteAsync($"/v1/r/foods/{f.Id}", Ct), HttpStatusCode.NoContent);

        (await Expect(client.GetAsync("/v1/r/menu", Ct), HttpStatusCode.OK)).GetProperty("foods").GetArrayLength().ShouldBe(0);
        (await fx.Api.Client().GetAsync($"/v1/foods/{f.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.PutAsJsonAsync($"/v1/r/foods/{f.Id}", FoodBody(main), Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Another_restaurants_food_is_404()
    {
        var (a, _, mine) = await MenuAsync();
        var (_, rb, cb) = await MenuAsync();
        var theirs = await _data.FoodAsync(rb, cb, "Theirs", 10_000, Ct);

        (await a.PutAsJsonAsync($"/v1/r/foods/{theirs.Id}", FoodBody(mine), Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await a.PatchAsJsonAsync($"/v1/r/foods/{theirs.Id}", new { available = false }, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await a.DeleteAsync($"/v1/r/foods/{theirs.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // ----- discount (B-25)

    private static object Discount(long price, string label = "special", DateTimeOffset? endsAt = null) => new { price, label, endsAt };

    [Fact]
    public async Task A_food_with_a_discount_shows_it_to_the_panel_and_to_customers()
    {
        var (client, _, main) = await MenuAsync();
        var ends = DateTimeOffset.UtcNow.AddDays(1);

        var food = await Expect(client.PostAsJsonAsync("/v1/r/foods", FoodBody(main, price: 200_000, discount: Discount(150_000, "festival", ends)), Ct), HttpStatusCode.Created);

        var d = food.GetProperty("discount");
        d.GetProperty("price").GetInt64().ShouldBe(150_000);
        d.GetProperty("label").GetString().ShouldBe("festival");
        DateTimeOffset.Parse(d.GetProperty("endsAt").GetString()!, CultureInfo.InvariantCulture).ShouldBe(ends, TimeSpan.FromMilliseconds(1));

        var customer = await Expect(fx.Api.Client().GetAsync($"/v1/foods/{food.GetProperty("id").GetString()}", Ct), HttpStatusCode.OK);
        customer.GetProperty("price").GetInt64().ShouldBe(150_000);
        customer.GetProperty("oldPrice").GetInt64().ShouldBe(200_000);
    }

    public static TheoryData<long, int> BadDiscounts => new()
    {
        { 200_000, 0 }, // not below the price
        { 199_000, 0 }, // 0.5% floors to 0
        { 18_000, 0 }, // 91%
        { 150_000, -1 }, // ends in the past
    };

    [Theory]
    [MemberData(nameof(BadDiscounts))]
    public async Task A_discount_breaking_the_rules_is_409_discount_invalid(long price, int endsInHours)
    {
        var (client, _, main) = await MenuAsync();
        var discount = Discount(price, endsAt: endsInHours == 0 ? null : DateTimeOffset.UtcNow.AddHours(endsInHours));

        await ExpectCode(client.PostAsJsonAsync("/v1/r/foods", FoodBody(main, price: 200_000, discount: discount), Ct), HttpStatusCode.Conflict, "DISCOUNT_INVALID");
    }

    [Fact]
    public async Task An_unknown_discount_label_is_422()
    {
        var (client, _, main) = await MenuAsync();

        (await client.PostAsJsonAsync("/v1/r/foods", FoodBody(main, price: 200_000, discount: Discount(150_000, "mega")), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Lowering_the_price_to_the_discount_price_is_409_discount_invalid()
    {
        var (client, rid, main) = await MenuAsync();
        var f = await _data.FoodAsync(rid, main, "Kebab", 200_000, Ct, discount: new DiscountInput(150_000, DiscountLabel.Special, null));

        await ExpectCode(client.PutAsJsonAsync($"/v1/r/foods/{f.Id}", FoodBody(main, price: 150_000, discount: Discount(150_000)), Ct), HttpStatusCode.Conflict, "DISCOUNT_INVALID");
    }

    [Fact]
    public async Task Patch_with_a_null_discount_ends_it_now()
    {
        var (client, rid, main) = await MenuAsync();
        var f = await _data.FoodAsync(rid, main, "Kebab", 200_000, Ct, discount: new DiscountInput(150_000, DiscountLabel.Special, null));

        await Expect(client.PatchAsync($"/v1/r/foods/{f.Id}", JsonContent.Create(JsonDocument.Parse("""{"discount":null}""").RootElement), Ct), HttpStatusCode.OK);

        var food = (await Expect(client.GetAsync("/v1/r/menu", Ct), HttpStatusCode.OK)).GetProperty("foods")[0];
        (!food.TryGetProperty("discount", out var d) || d.ValueKind == JsonValueKind.Null).ShouldBeTrue();
        food.GetProperty("available").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Patch_with_a_new_discount_is_422_use_put()
    {
        var (client, rid, main) = await MenuAsync();
        var f = await _data.FoodAsync(rid, main, "Kebab", 200_000, Ct);

        (await client.PatchAsJsonAsync($"/v1/r/foods/{f.Id}", new { discount = Discount(150_000) }, Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task An_empty_patch_is_422()
    {
        var (client, rid, main) = await MenuAsync();
        var f = await _data.FoodAsync(rid, main, "Kebab", 200_000, Ct);

        (await client.PatchAsJsonAsync($"/v1/r/foods/{f.Id}", new { }, Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task An_expired_discount_is_not_shown_even_before_the_sweeper_runs()
    {
        var (client, rid, main) = await MenuAsync();
        var f = await _data.FoodAsync(rid, main, "Kebab", 200_000, Ct, discount: new DiscountInput(150_000, DiscountLabel.Special, DateTimeOffset.UtcNow.AddSeconds(2)));
        await Task.Delay(TimeSpan.FromSeconds(2.5), Ct);

        var panel = (await Expect(client.GetAsync("/v1/r/menu", Ct), HttpStatusCode.OK)).GetProperty("foods")[0];
        var customer = await Expect(fx.Api.Client().GetAsync($"/v1/foods/{f.Id}", Ct), HttpStatusCode.OK);

        (!panel.TryGetProperty("discount", out var pd) || pd.ValueKind == JsonValueKind.Null).ShouldBeTrue();
        customer.GetProperty("price").GetInt64().ShouldBe(200_000);
        customer.GetProperty("oldPrice").ValueKind.ShouldBe(JsonValueKind.Null);
    }
}

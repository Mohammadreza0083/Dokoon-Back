using System.Globalization;
using System.Net;
using System.Text.Json;
using Dokoon.Modules.Catalog.Domain.Menu;
using Dokoon.Modules.Catalog.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Api.IntegrationTests.Catalog;

/// <summary>
/// E4 T7 (B-27): home sections, search and search suggestions for guests and customers. Tests
/// pass the center of their own city, or a unique word, so they never see each other's data.
/// </summary>
public sealed class HomeAndSearchTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly CatalogTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string At(string path, SeededCity c, string extra = "")
        => string.Create(CultureInfo.InvariantCulture, $"{path}?lat={c.Center.Lat}&lng={c.Center.Lng}{extra}");

    private static string Search(SeededCity c, string q) => At("/v1/search", c, "&q=" + Uri.EscapeDataString(q));

    private HttpClient? _customer;

    /// <summary>One signed-in customer per test for the authenticated discovery flow.</summary>
    private async Task<HttpClient> Customer() => _customer ??= await fx.SignedInAsync();

    private async Task<JsonElement> Get(string url, HttpClient? client = null)
    {
        var res = await (client ?? await Customer()).GetAsync(url, Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.OK, await res.Content.ReadAsStringAsync(Ct));
        return await CatalogTestData.Json(res, Ct);
    }

    private static string[] Names(JsonElement cards) => cards.EnumerateArray().Select(c => c.GetProperty("name").GetString()!).ToArray();

    private static JsonElement Section(JsonElement home, string id)
        => home.GetProperty("sections").EnumerateArray().Single(s => s.GetProperty("id").GetString() == id);

    private static string Unique() => "w" + Guid.NewGuid().ToString("N")[..10];

    // ----- /home

    [Fact]
    public async Task Home_has_no_banners_until_campaigns_exist()
    {
        var city = await _data.CityAsync(Ct);
        await _data.RestaurantAsync(city, Ct);

        (await Get(At("/v1/home", city))).GetProperty("banners").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Home_categories_are_the_active_cuisines_by_sort()
    {
        var city = await _data.CityAsync(Ct);
        var second = await _data.CuisineAsync("burger", "Burger", 1_000_002, Ct);
        var first = await _data.CuisineAsync("pizza", "Pizza", 1_000_001, Ct);
        var hidden = await _data.CuisineAsync("hidden", "Hidden", 1_000_003, Ct);
        await using (var context = CatalogDbContext.Create(fx.AppConnection))
        {
            (await context.Cuisines.SingleAsync(c => c.Id == hidden.Id, Ct)).Deactivate();
            await context.SaveChangesAsync(Ct);
        }

        var ids = (await Get(At("/v1/home", city))).GetProperty("categories").EnumerateArray().Select(c => c.GetProperty("id").GetString()).ToList();

        ids.ShouldContain(first.Id.ToString());
        ids.ShouldContain(second.Id.ToString());
        ids.ShouldNotContain(hidden.Id.ToString());
        ids.IndexOf(first.Id.ToString()).ShouldBeLessThan(ids.IndexOf(second.Id.ToString()));
    }

    [Fact]
    public async Task Top_rated_lists_the_best_rated_first_and_at_most_ten()
    {
        var city = await _data.CityAsync(Ct);
        for (var i = 0; i < 12; i++)
        {
            var rating = 3.0 + (i * 0.15);
            await _data.RestaurantAsync(city, Ct, name: "R" + i.ToString("00", CultureInfo.InvariantCulture), dLat: 0.01 + (i * 0.005), configure: r => r.SetRating(rating, 10));
        }

        var top = Section(await Get(At("/v1/home", city)), "top_rated").GetProperty("restaurants");

        top.GetArrayLength().ShouldBe(10);
        Names(top)[0].ShouldBe("R11");
        top.EnumerateArray().Select(c => c.GetProperty("rating").GetDouble()).ShouldBeInOrder(SortDirection.Descending);
    }

    [Fact]
    public async Task Discounted_lists_restaurants_with_an_active_food_discount()
    {
        var city = await _data.CityAsync(Ct);
        var deal = await _data.RestaurantAsync(city, Ct, name: "Deal", dLat: 0.02);
        var plain = await _data.RestaurantAsync(city, Ct, name: "Plain", dLat: 0.03);
        var cat = await _data.CategoryAsync(deal.Id, "Main", 1, Ct);
        await _data.FoodAsync(deal.Id, cat.Id, "Pizza", 200_000, Ct, discount: new DiscountInput(150_000, DiscountLabel.Special, null));
        var plainCat = await _data.CategoryAsync(plain.Id, "Main", 1, Ct);
        await _data.FoodAsync(plain.Id, plainCat.Id, "Pizza", 200_000, Ct);

        Names(Section(await Get(At("/v1/home", city)), "discounted").GetProperty("restaurants")).ShouldBe(["Deal"]);
    }

    [Fact]
    public async Task New_lists_restaurants_of_the_last_thirty_days_newest_first()
    {
        var city = await _data.CityAsync(Ct);
        await _data.RestaurantAsync(city, Ct, name: "Old", dLat: 0.02, createdAt: DateTimeOffset.UtcNow.AddDays(-31));
        await _data.RestaurantAsync(city, Ct, name: "Week", dLat: 0.03, createdAt: DateTimeOffset.UtcNow.AddDays(-7));
        await _data.RestaurantAsync(city, Ct, name: "Today", dLat: 0.04);

        Names(Section(await Get(At("/v1/home", city)), "new").GetProperty("restaurants")).ShouldBe(["Today", "Week"]);
    }

    [Fact]
    public async Task Empty_sections_are_left_out_and_ids_are_stable()
    {
        var city = await _data.CityAsync(Ct);
        await _data.RestaurantAsync(city, Ct, createdAt: DateTimeOffset.UtcNow.AddDays(-60));

        var ids = (await Get(At("/v1/home", city))).GetProperty("sections").EnumerateArray().Select(s => s.GetProperty("id").GetString()).ToArray();

        ids.ShouldBe(["top_rated"]);
    }

    [Fact]
    public async Task Home_sections_only_show_visible_restaurants_of_the_location()
    {
        var city = await _data.CityAsync(Ct);
        var other = await _data.CityAsync(Ct);
        await _data.RestaurantAsync(city, Ct, name: "Here");
        await _data.RestaurantAsync(city, Ct, name: "Pending", dLat: 0.02, active: false);
        await _data.RestaurantAsync(other, Ct, name: "Elsewhere");

        var all = (await Get(At("/v1/home", city))).GetProperty("sections").EnumerateArray()
            .SelectMany(s => Names(s.GetProperty("restaurants"))).Distinct().ToArray();

        all.ShouldBe(["Here"]);
    }

    [Fact]
    public async Task Home_section_titles_contain_no_persian_text_from_the_server()
    {
        var city = await _data.CityAsync(Ct);
        await _data.RestaurantAsync(city, Ct);

        var home = await Get(At("/v1/home", city));

        foreach (var s in home.GetProperty("sections").EnumerateArray())
            (s.GetProperty("title").GetString() ?? string.Empty).ShouldNotMatch("[\u0600-\u06FF]");
    }

    // ----- /search

    [Fact]
    public async Task Search_finds_restaurants_by_name_and_foods_by_name()
    {
        var city = await _data.CityAsync(Ct);
        var word = Unique();
        var r = await _data.RestaurantAsync(city, Ct, name: "House " + word);
        var other = await _data.RestaurantAsync(city, Ct, name: "Grill", dLat: 0.02);
        var cat = await _data.CategoryAsync(other.Id, "Main", 1, Ct);
        await _data.FoodAsync(other.Id, cat.Id, "Kebab " + word, 100_000, Ct);

        var body = await Get(Search(city, word));

        Names(body.GetProperty("restaurants")).ShouldBe(["House " + word]);
        var hit = body.GetProperty("foods").EnumerateArray().Single();
        hit.GetProperty("food").GetProperty("title").GetString().ShouldBe("Kebab " + word);
        hit.GetProperty("restaurant").GetProperty("id").GetString().ShouldBe(other.Id.ToString());
        body.GetProperty("restaurants")[0].GetProperty("id").GetString().ShouldBe(r.Id.ToString());
    }

    [Fact]
    public async Task Search_ignores_arabic_and_persian_letter_variants()
    {
        var city = await _data.CityAsync(Ct);
        await _data.RestaurantAsync(city, Ct, name: "\u06A9\u0628\u0627\u0628\u06CC \u0631\u0636\u0627"); // keh, persian yeh

        var body = await Get(Search(city, "\u0643\u0628\u0627\u0628\u064A")); // arabic kaf and yeh

        body.GetProperty("restaurants").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Search_tolerates_a_typo()
    {
        var city = await _data.CityAsync(Ct);
        await _data.RestaurantAsync(city, Ct, name: "Margherita");

        Names((await Get(Search(city, "margherta"))).GetProperty("restaurants")).ShouldBe(["Margherita"]);
    }

    [Fact]
    public async Task Search_skips_hidden_restaurants_and_deleted_foods()
    {
        var city = await _data.CityAsync(Ct);
        var word = Unique();
        await _data.RestaurantAsync(city, Ct, name: "Pending " + word, active: false);
        var live = await _data.RestaurantAsync(city, Ct, name: "Live", dLat: 0.02);
        var cat = await _data.CategoryAsync(live.Id, "Main", 1, Ct);
        var f = await _data.FoodAsync(live.Id, cat.Id, "Gone " + word, 10_000, Ct);
        await _data.UpdateFoodAsync(f.Id, x => x.Delete(DateTimeOffset.UtcNow), Ct);

        var body = await Get(Search(city, word));

        body.GetProperty("restaurants").GetArrayLength().ShouldBe(0);
        body.GetProperty("foods").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Search_returns_at_most_ten_restaurants_and_twenty_foods()
    {
        var city = await _data.CityAsync(Ct);
        var word = Unique();
        var host = await _data.RestaurantAsync(city, Ct, name: "Host");
        var cat = await _data.CategoryAsync(host.Id, "Main", 1, Ct);
        for (var i = 0; i < 12; i++) await _data.RestaurantAsync(city, Ct, name: $"{word} {i}", dLat: 0.01 + (i * 0.005));
        for (var i = 0; i < 22; i++) await _data.FoodAsync(host.Id, cat.Id, $"{word} {i}", 10_000, Ct);

        var body = await Get(Search(city, word));

        body.GetProperty("restaurants").GetArrayLength().ShouldBe(10);
        body.GetProperty("foods").GetArrayLength().ShouldBe(20);
    }

    [Fact]
    public async Task Search_with_a_location_skips_other_cities()
    {
        var city = await _data.CityAsync(Ct);
        var other = await _data.CityAsync(Ct);
        var word = Unique();
        await _data.RestaurantAsync(other, Ct, name: "Far " + word);

        (await Get(Search(city, word))).GetProperty("restaurants").GetArrayLength().ShouldBe(0);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("   b   ")]
    [InlineData("\u200C\u200Ca\u200C")]
    public async Task A_query_shorter_than_two_characters_is_422(string q)
    {
        var city = await _data.CityAsync(Ct);

        (await (await Customer()).GetAsync(Search(city, q), Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task A_query_longer_than_sixty_characters_is_422()
    {
        var city = await _data.CityAsync(Ct);

        (await (await Customer()).GetAsync(Search(city, new string('x', 61)), Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task A_missing_query_is_422()
        => (await (await Customer()).GetAsync("/v1/search", Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

    // ----- /search/suggestions

    [Fact]
    public async Task A_new_customer_has_no_recent_queries()
        => (await Get("/v1/search/suggestions")).GetProperty("recent").GetArrayLength().ShouldBe(0);

    // ----- access

    [Theory]
    [InlineData("home")]
    [InlineData("search")]
    [InlineData("suggestions")]
    public async Task Home_and_search_are_available_without_a_customer_session(string surface)
    {
        var city = await _data.CityAsync(Ct);
        const string name = "Public Pizza";
        await _data.RestaurantAsync(city, Ct, name: name);
        var url = surface switch
        {
            "home" => At("/v1/home", city),
            "search" => Search(city, "public pizza"),
            _ => "/v1/search/suggestions",
        };
        var guest = await Get(url, fx.Api.Client());
        var restaurant = await Get(url, await fx.SignedInAsync("restaurant"));
        if (surface == "suggestions")
        {
            guest.GetProperty("recent").GetArrayLength().ShouldBe(0);
            restaurant.GetProperty("recent").GetArrayLength().ShouldBe(0);
        }
        else if (surface == "search")
        {
            Names(guest.GetProperty("restaurants")).ShouldContain(name);
        }
        else
        {
            Names(Section(guest, "top_rated").GetProperty("restaurants")).ShouldContain(name);
        }
    }

    [Fact]
    public async Task Recent_queries_are_the_users_last_distinct_searches_with_results_newest_first()
    {
        var city = await _data.CityAsync(Ct);
        var client = await fx.SignedInAsync();
        var words = Enumerable.Range(0, 12).Select(_ => Unique()).ToArray();
        foreach (var w in words) await _data.RestaurantAsync(city, Ct, name: w, dLat: 0.01 + (Array.IndexOf(words, w) * 0.005));
        foreach (var w in words) await Get(Search(city, w), client);
        await Get(Search(city, words[^1].ToUpperInvariant()), client); // the same query again
        await Get(Search(city, Unique()), client); // no results: not recorded

        var recent = (await Get("/v1/search/suggestions", client)).GetProperty("recent").EnumerateArray().Select(x => x.GetString()).ToArray();

        recent.Length.ShouldBe(10);
        recent[0].ShouldBe(words[^1]);
        recent.ShouldBe(words.Reverse().Take(10).ToArray());
    }

    [Fact]
    public async Task Recent_queries_belong_to_their_user_only()
    {
        var city = await _data.CityAsync(Ct);
        var word = Unique();
        await _data.RestaurantAsync(city, Ct, name: word);
        await Get(Search(city, word), await fx.SignedInAsync());

        (await Get("/v1/search/suggestions", await fx.SignedInAsync())).GetProperty("recent").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task A_query_becomes_popular_only_after_three_different_searchers()
    {
        var city = await _data.CityAsync(Ct);
        var word = Unique();
        await _data.RestaurantAsync(city, Ct, name: word);
        var one = await fx.SignedInAsync();
        for (var i = 0; i < 5; i++) await Get(Search(city, word), one);
        await Get(Search(city, word), await fx.SignedInAsync());

        Popular(await Get("/v1/search/suggestions")).ShouldNotContain(word);

        await Get(Search(city, word), await fx.SignedInAsync());

        Popular(await Get("/v1/search/suggestions")).ShouldContain(word);
    }

    private static string?[] Popular(JsonElement body) => body.GetProperty("popular").EnumerateArray().Select(x => x.GetString()).ToArray();

    [Fact]
    public async Task Search_text_is_never_logged()
    {
        var city = await _data.CityAsync(Ct);
        var word = Unique();
        await _data.RestaurantAsync(city, Ct, name: word);

        await Get(Search(city, word));

        fx.Api.Logs.Events.ShouldNotContain(e => e.RenderMessage(null).Contains(word, StringComparison.Ordinal)
            || e.Properties.Values.Any(v => v.ToString().Contains(word, StringComparison.Ordinal)));
    }
}

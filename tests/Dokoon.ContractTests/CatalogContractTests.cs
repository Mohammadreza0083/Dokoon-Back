using System.Globalization;
using System.Text.Json.Nodes;
using Dokoon.Api.IntegrationTests;
using Dokoon.Api.IntegrationTests.Catalog;
using Dokoon.Modules.Catalog.Domain.Menu;

namespace Dokoon.ContractTests;

/// <summary>E4 T3 and T7 (B-22, B-27): customer discovery answers match the customer contract.</summary>
public sealed class CatalogContractTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly CatalogTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<(SeededCity City, Guid RestaurantId, Guid FoodId)> SeedAsync()
    {
        var city = await _data.CityAsync(Ct);
        var r = await _data.RestaurantAsync(city, Ct, configure: x => x.SetRating(4.2, 9));
        var cat = await _data.CategoryAsync(r.Id, "Mains", 1, Ct);
        var food = await _data.FoodAsync(r.Id, cat.Id, "Pizza", 300_000, Ct,
            groups: [new OptionGroupInput(null, "Extras", false, 1, [new OptionItemInput(null, "Cheese", 20_000)])],
            discount: new DiscountInput(250_000, DiscountLabel.Festival, DateTimeOffset.UtcNow.AddDays(3)));
        return (city, r.Id, food.Id);
    }

    private static void ShouldMatch(string schema, JsonNode body)
        => ContractDocument.Load("customer").Validate(schema, body).IsValid.ShouldBeTrue(body.ToJsonString());

    [Fact]
    public async Task The_restaurant_list_matches_RestaurantPage()
    {
        var (city, _, _) = await SeedAsync();
        var url = string.Create(CultureInfo.InvariantCulture, $"/v1/restaurants?lat={city.Center.Lat}&lng={city.Center.Lng}");

        ShouldMatch("RestaurantPage", JsonNode.Parse(await (await fx.SignedInAsync()).GetStringAsync(url, Ct))!);
    }

    [Fact]
    public async Task A_restaurant_matches_Restaurant()
    {
        var (_, id, _) = await SeedAsync();

        ShouldMatch("Restaurant", JsonNode.Parse(await (await fx.SignedInAsync()).GetStringAsync($"/v1/restaurants/{id}", Ct))!);
    }

    [Fact]
    public async Task Every_menu_category_matches_MenuCategory()
    {
        var (_, id, _) = await SeedAsync();

        var menu = JsonNode.Parse(await (await fx.SignedInAsync()).GetStringAsync($"/v1/restaurants/{id}/menu", Ct))!.AsArray();

        menu.Count.ShouldBeGreaterThan(0);
        foreach (var category in menu) ShouldMatch("MenuCategory", category!);
    }

    [Fact]
    public async Task A_food_matches_Food()
    {
        var (_, _, foodId) = await SeedAsync();

        ShouldMatch("Food", JsonNode.Parse(await (await fx.SignedInAsync()).GetStringAsync($"/v1/foods/{foodId}", Ct))!);
    }
    [Fact]
    public async Task Home_matches_Home()
    {
        var (city, _, _) = await SeedAsync();
        var url = string.Create(CultureInfo.InvariantCulture, $"/v1/home?lat={city.Center.Lat}&lng={city.Center.Lng}");

        ShouldMatch("Home", JsonNode.Parse(await (await fx.SignedInAsync()).GetStringAsync(url, Ct))!);
    }

    [Fact]
    public async Task Every_search_hit_matches_RestaurantCard_and_FoodHit()
    {
        var (city, _, _) = await SeedAsync();
        var url = string.Create(CultureInfo.InvariantCulture, $"/v1/search?q=pizza&lat={city.Center.Lat}&lng={city.Center.Lng}");

        var body = JsonNode.Parse(await (await fx.SignedInAsync()).GetStringAsync(url, Ct))!;

        body["foods"]!.AsArray().Count.ShouldBeGreaterThan(0);
        foreach (var hit in body["foods"]!.AsArray()) ShouldMatch("FoodHit", hit!);
        foreach (var card in body["restaurants"]!.AsArray()) ShouldMatch("RestaurantCard", card!);
    }
}

using Dokoon.Api.IntegrationTests.Catalog;
using Npgsql;

namespace Dokoon.Api.IntegrationTests.E9;

public sealed class E9ModulesBootTests(ApiStackFixture fixture) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task E9_schemas_and_tables_exist_and_food_rating_starts_at_zero()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new NpgsqlConnection(fixture.AppConnection);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            SELECT table_schema || '.' || table_name
            FROM information_schema.tables
            WHERE table_schema IN ('promotions', 'reviews', 'notifications')
            """, connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var tables = new HashSet<string>(StringComparer.Ordinal);
        while (await reader.ReadAsync(ct))
        {
            tables.Add(reader.GetString(0));
        }

        string[] expected =
        [
            "promotions.promo_codes", "promotions.promo_reservations", "promotions.campaigns",
            "reviews.food_reviews", "reviews.food_review_stats", "reviews.banned_terms",
            "notifications.notifications", "notifications.deliveries", "notifications.push_subscriptions",
            "promotions.outbox_messages", "promotions.inbox_messages",
            "reviews.outbox_messages", "reviews.inbox_messages",
            "notifications.outbox_messages", "notifications.inbox_messages",
        ];
        expected.ShouldAllBe(table => tables.Contains(table));

        var data = new CatalogTestData(fixture);
        var city = await data.CityAsync(ct);
        var restaurant = await data.RestaurantAsync(city, ct);
        var category = await data.CategoryAsync(restaurant.Id, "Main", 1, ct);
        var food = await data.FoodAsync(restaurant.Id, category.Id, "Pizza", 200_000, ct);
        using var client = fixture.Api.Client();
        using var response = await client.GetAsync($"/v1/foods/{food.Id}", ct);
        response.EnsureSuccessStatusCode();
        var json = await CatalogTestData.Json(response, ct);
        json.GetProperty("rating").GetDouble().ShouldBe(0);
        json.GetProperty("reviews").GetInt32().ShouldBe(0);

        await data.UpdateFoodAsync(food.Id, persisted => persisted.SetRating(4.25, 8), ct);

        using var ratedResponse = await client.GetAsync($"/v1/foods/{food.Id}", ct);
        ratedResponse.EnsureSuccessStatusCode();
        var ratedJson = await CatalogTestData.Json(ratedResponse, ct);
        ratedJson.GetProperty("rating").GetDouble().ShouldBe(4.25);
        ratedJson.GetProperty("reviews").GetInt32().ShouldBe(8);
    }
}

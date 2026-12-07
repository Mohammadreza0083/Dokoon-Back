using System.Globalization;
using System.Net;
using System.Text.Json;
using Npgsql;

namespace Dokoon.Api.IntegrationTests.Catalog;

/// <summary>
/// E4 T8 (B-21): a customer's saved restaurants. PUT and DELETE are idempotent; the list is a cursor page
/// of RestaurantCard, newest first; cards everywhere carry isFavorite for the signed-in customer.
/// </summary>
public sealed class FavoriteEndpointTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly CatalogTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Path(Guid id) => $"/v1/favorites/restaurants/{id}";

    private static async Task<JsonElement> Page(HttpClient client, string query = "")
    {
        var res = await client.GetAsync("/v1/favorites/restaurants" + query, Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.OK, await res.Content.ReadAsStringAsync(Ct));
        return await CatalogTestData.Json(res, Ct);
    }

    private static string[] Ids(JsonElement page) => page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetString()!).ToArray();

    private async Task<long> RowsAsync(Guid userId)
    {
        await using var conn = new NpgsqlConnection(fx.AppConnection);
        await conn.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand("select count(*) from customers.favorite_restaurants where user_id = @u", conn);
        cmd.Parameters.AddWithValue("u", userId);
        return (long)(await cmd.ExecuteScalarAsync(Ct))!;
    }

    private async Task<(HttpClient Client, Guid UserId)> CustomerAsync()
    {
        var phone = ApiStackFixture.NewPhone();
        var client = await fx.SignedInAsync(phone: phone);
        return (client, await _data.UserIdOfAsync(phone, Ct));
    }

    [Theory]
    [InlineData("GET", "/v1/favorites/restaurants")]
    [InlineData("PUT", "/v1/favorites/restaurants/00000000-0000-0000-0000-000000000001")]
    [InlineData("DELETE", "/v1/favorites/restaurants/00000000-0000-0000-0000-000000000001")]
    public async Task Favorites_need_a_customer_session(string method, string path)
    {
        (await fx.Api.Client().SendAsync(new HttpRequestMessage(new HttpMethod(method), path), Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await (await fx.SignedInAsync("restaurant")).SendAsync(new HttpRequestMessage(new HttpMethod(method), path), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Saving_is_204_and_idempotent()
    {
        var city = await _data.CityAsync(Ct);
        var r = await _data.RestaurantAsync(city, Ct);
        var (client, user) = await CustomerAsync();

        (await client.PutAsync(Path(r.Id), null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await client.PutAsync(Path(r.Id), null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await RowsAsync(user)).ShouldBe(1);
        Ids(await Page(client)).ShouldBe([r.Id.ToString()]);
    }

    [Fact]
    public async Task A_hidden_or_unknown_restaurant_is_404()
    {
        var city = await _data.CityAsync(Ct);
        var pending = await _data.RestaurantAsync(city, Ct, active: false);
        var (client, user) = await CustomerAsync();

        (await client.PutAsync(Path(pending.Id), null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.PutAsync(Path(Guid.CreateVersion7()), null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await RowsAsync(user)).ShouldBe(0);
    }

    [Fact]
    public async Task The_201st_favorite_is_422_favorite_limit_reached()
    {
        var city = await _data.CityAsync(Ct);
        var r = await _data.RestaurantAsync(city, Ct);
        var (client, user) = await CustomerAsync();
        await using (var conn = new NpgsqlConnection(fx.AppConnection))
        {
            await conn.OpenAsync(Ct);
            await using var cmd = new NpgsqlCommand(
                "insert into customers.favorite_restaurants (user_id, restaurant_id, created_at) select @u, gen_random_uuid(), now() from generate_series(1, 200)", conn);
            cmd.Parameters.AddWithValue("u", user);
            await cmd.ExecuteNonQueryAsync(Ct);
        }

        var res = await client.PutAsync(Path(r.Id), null, Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await CatalogTestData.Json(res, Ct)).GetProperty("code").GetString().ShouldBe("FAVORITE_LIMIT_REACHED");
    }

    [Fact]
    public async Task Removing_is_204_even_when_it_was_not_saved()
    {
        var city = await _data.CityAsync(Ct);
        var r = await _data.RestaurantAsync(city, Ct);
        var (client, user) = await CustomerAsync();
        await client.PutAsync(Path(r.Id), null, Ct);

        (await client.DeleteAsync(Path(r.Id), Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await client.DeleteAsync(Path(r.Id), Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await client.DeleteAsync(Path(Guid.CreateVersion7()), Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await RowsAsync(user)).ShouldBe(0);
    }

    [Fact]
    public async Task The_list_is_newest_first_and_paged_with_a_cursor()
    {
        var city = await _data.CityAsync(Ct);
        var (client, _) = await CustomerAsync();
        var saved = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            var r = await _data.RestaurantAsync(city, Ct, name: "F" + i, dLat: 0.01 + (i * 0.01));
            (await client.PutAsync(Path(r.Id), null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
            saved.Add(r.Id);
        }

        var first = await Page(client, "?limit=2");
        var second = await Page(client, "?limit=2&cursor=" + Uri.EscapeDataString(first.GetProperty("nextCursor").GetString()!));
        var third = await Page(client, "?limit=2&cursor=" + Uri.EscapeDataString(second.GetProperty("nextCursor").GetString()!));

        Ids(first).Concat(Ids(second)).Concat(Ids(third)).ShouldBe(saved.AsEnumerable().Reverse().Select(g => g.ToString()));
        (!third.TryGetProperty("nextCursor", out var end) || end.ValueKind == JsonValueKind.Null).ShouldBeTrue();
    }

    [Fact]
    public async Task A_bad_cursor_or_limit_is_422()
    {
        var (client, _) = await CustomerAsync();

        (await client.GetAsync("/v1/favorites/restaurants?cursor=not-a-cursor", Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await client.GetAsync("/v1/favorites/restaurants?limit=0", Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await client.GetAsync("/v1/favorites/restaurants?limit=101", Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task A_restaurant_that_is_no_longer_visible_drops_out_of_the_list_but_comes_back()
    {
        var city = await _data.CityAsync(Ct);
        var r = await _data.RestaurantAsync(city, Ct);
        var (client, user) = await CustomerAsync();
        await client.PutAsync(Path(r.Id), null, Ct);

        await _data.UpdateAsync(r.Id, x => x.Suspend(), Ct);
        Ids(await Page(client)).ShouldBeEmpty();
        (await RowsAsync(user)).ShouldBe(1);

        await _data.UpdateAsync(r.Id, x => x.Activate(), Ct);
        Ids(await Page(client)).ShouldBe([r.Id.ToString()]);
    }

    [Fact]
    public async Task Each_customer_sees_only_their_own_favorites()
    {
        var city = await _data.CityAsync(Ct);
        var r = await _data.RestaurantAsync(city, Ct);
        var (a, _) = await CustomerAsync();
        var (b, _) = await CustomerAsync();
        await a.PutAsync(Path(r.Id), null, Ct);

        Ids(await Page(b)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Cards_carry_is_favorite_for_the_signed_in_customer_only()
    {
        var city = await _data.CityAsync(Ct);
        var liked = await _data.RestaurantAsync(city, Ct, name: "Liked");
        await _data.RestaurantAsync(city, Ct, name: "Other", dLat: 0.02);
        var (client, _) = await CustomerAsync();
        await client.PutAsync(Path(liked.Id), null, Ct);
        var url = string.Create(CultureInfo.InvariantCulture, $"/v1/restaurants?lat={city.Center.Lat}&lng={city.Center.Lng}");

        var mine = (await CatalogTestData.Json(await client.GetAsync(url, Ct), Ct)).GetProperty("items").EnumerateArray()
            .ToDictionary(c => c.GetProperty("name").GetString()!, c => c.GetProperty("isFavorite").GetBoolean());
        var other = (await CatalogTestData.Json(await (await fx.SignedInAsync()).GetAsync(url, Ct), Ct)).GetProperty("items").EnumerateArray()
            .Select(c => c.TryGetProperty("isFavorite", out var f) && f.ValueKind == JsonValueKind.True).ToArray();

        mine.ShouldBe(new Dictionary<string, bool> { ["Liked"] = true, ["Other"] = false }, ignoreOrder: true);
        other.ShouldAllBe(f => !f);
        (await Page(client)).GetProperty("items")[0].GetProperty("isFavorite").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Deleting_the_account_removes_its_favorites()
    {
        var city = await _data.CityAsync(Ct);
        var r = await _data.RestaurantAsync(city, Ct);
        var (client, user) = await CustomerAsync();
        await client.PutAsync(Path(r.Id), null, Ct);

        (await client.DeleteAsync("/v1/me", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var rows = 1L;
        for (var i = 0; i < 100 && rows != 0; i++)
        {
            await Task.Delay(100, Ct);
            rows = await RowsAsync(user);
        }

        rows.ShouldBe(0);
    }
}

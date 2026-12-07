using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Modules.Catalog.Domain.Cuisines;
using Dokoon.Modules.Catalog.Domain.Menu;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Dokoon.Modules.Catalog.Infrastructure.Persistence;
using Dokoon.Modules.Geo.Domain.Cities;
using Dokoon.Modules.Geo.Domain.Zones;
using Dokoon.Modules.Geo.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Dokoon.Api.IntegrationTests.Catalog;

/// <summary>A served city with one square zone of 0.1 degree; <see cref="Center"/> is inside it.</summary>
public sealed record SeededCity(Guid CityId, double SouthLat, double WestLng)
{
    public (double Lat, double Lng) Center => (SouthLat + 0.05, WestLng + 0.05);

    public GeoPoint At(double dLat, double dLng) => GeoPoint.Create(SouthLat + dLat, WestLng + dLng).Value;
}

/// <summary>
/// E4: seeds restaurants, menus and cuisines straight into the catalog schema through the domain
/// (restaurants come from seeds until E5, owner decision 4). The catalog migration must be part of
/// <see cref="ApiStackFixture"/>'s MigrateAsync.
/// </summary>
public sealed class CatalogTestData(ApiStackFixture fx)
{
    private static readonly GeometryFactory Factory = new(new PrecisionModel(), 4326);

    /// <summary>The same instant the API reads from its TimeProvider is not controllable here, so restaurants are open all day.</summary>
    public static WeeklySchedule AllDay()
        => WeeklySchedule.Create(Enumerable.Range(0, 7).Select(d => new DayHours(d, true, new TimeOnly(0, 0), new TimeOnly(23, 59))).ToArray()).Value;

    public static WeeklySchedule NeverToday()
    {
        var today = WeeklySchedule.DayIndexOf(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, CatalogTime.Tehran).DayOfWeek);
        var tomorrow = (today + 1) % 7;
        return WeeklySchedule.Create(Enumerable.Range(0, 7)
            .Select(d => d == tomorrow ? new DayHours(d, true, new TimeOnly(12, 0), new TimeOnly(16, 0)) : new DayHours(d, false, null, null))
            .ToArray()).Value;
    }

    public async Task<SeededCity> CityAsync(CancellationToken ct)
    {
        var lng = -150 + Random.Shared.Next(0, 280) + Random.Shared.NextDouble() * 0.5;
        var lat = -50 + Random.Shared.Next(0, 90) + Random.Shared.NextDouble() * 0.5;
        var ring = Factory.CreateLinearRing(
        [
            new Coordinate(lng, lat), new Coordinate(lng + 0.1, lat), new Coordinate(lng + 0.1, lat + 0.1),
            new Coordinate(lng, lat + 0.1), new Coordinate(lng, lat),
        ]);
        await using var context = GeoDbContext.Create(fx.AppConnection);
        var city = City.Create("Cat-" + Ids.New().ToString("N")[..6], GeoPoint.Create(lat + 0.05, lng + 0.05).Value, 5);
        context.Cities.Add(city);
        context.Zones.Add(ServiceZone.Create(city.Id, "Zone", Factory.CreateMultiPolygon([Factory.CreatePolygon(ring)])));
        await context.SaveChangesAsync(ct);
        return new SeededCity(city.Id, lat, lng);
    }

    public async Task<Guid> UserIdOfAsync(string phone, CancellationToken ct)
    {
        await using var identity = IdentityDbContext.Create(fx.AppConnection);
        return await identity.Users.Where(u => u.Phone == phone).Select(u => u.Id).SingleAsync(ct);
    }

    /// <summary>A restaurant manager signed in with bearer, and the restaurant they manage.</summary>
    public async Task<(HttpClient Client, Restaurant Restaurant)> ManagerAsync(SeededCity city, CancellationToken ct, Action<Restaurant>? configure = null)
    {
        var phone = ApiStackFixture.NewPhone();
        var client = await fx.SignedInAsync("restaurant", phone);
        var restaurant = await RestaurantAsync(city, ct, manager: await UserIdOfAsync(phone, ct), configure: configure);
        return (client, restaurant);
    }

    public async Task<Restaurant> RestaurantAsync(
        SeededCity city, CancellationToken ct, string name = "Test Kitchen", double dLat = 0.05, double dLng = 0.06,
        Guid? manager = null, bool active = true, Action<Restaurant>? configure = null, DateTimeOffset? createdAt = null)
    {
        var restaurant = Restaurant.Create(
            manager ?? Ids.New(), new RestaurantDetails(name, "Grill", "Test street number 12", city.At(dLat, dLng), "02100000000"),
            city.CityId, 20_000, createdAt ?? DateTimeOffset.UtcNow).Value;
        restaurant.SetSchedule(AllDay());
        if (active) restaurant.Activate();
        configure?.Invoke(restaurant);
        await using var context = CatalogDbContext.Create(fx.AppConnection);
        context.Restaurants.Add(restaurant);
        await context.SaveChangesAsync(ct);
        return restaurant;
    }

    /// <summary>Loads, changes and saves a restaurant (status, switch, rating...).</summary>
    public async Task UpdateAsync(Guid restaurantId, Action<Restaurant> change, CancellationToken ct)
    {
        await using var context = CatalogDbContext.Create(fx.AppConnection);
        change(await context.Restaurants.SingleAsync(r => r.Id == restaurantId, ct));
        await context.SaveChangesAsync(ct);
    }

    public async Task<Cuisine> CuisineAsync(string slug, string title, int sort, CancellationToken ct)
    {
        var cuisine = Cuisine.Create(slug + "-" + Ids.New().ToString("N")[..6], title, sort);
        await using var context = CatalogDbContext.Create(fx.AppConnection);
        context.Cuisines.Add(cuisine);
        await context.SaveChangesAsync(ct);
        return cuisine;
    }

    public async Task<MenuCategory> CategoryAsync(Guid restaurantId, string label, int sort, CancellationToken ct)
    {
        var category = MenuCategory.Create(restaurantId, label, sort, DateTimeOffset.UtcNow).Value;
        await using var context = CatalogDbContext.Create(fx.AppConnection);
        context.Categories.Add(category);
        await context.SaveChangesAsync(ct);
        return category;
    }

    public async Task<Food> FoodAsync(
        Guid restaurantId, Guid categoryId, string name, long price, CancellationToken ct, bool available = true,
        IReadOnlyList<OptionGroupInput>? groups = null, DiscountInput? discount = null)
    {
        var food = Food.Create(restaurantId, new FoodDetails(name, "Tasty", price, categoryId, null, available), groups, discount, DateTimeOffset.UtcNow).Value;
        await using var context = CatalogDbContext.Create(fx.AppConnection);
        context.Foods.Add(food);
        await context.SaveChangesAsync(ct);
        return food;
    }

    public async Task UpdateFoodAsync(Guid foodId, Action<Food> change, CancellationToken ct)
    {
        await using var context = CatalogDbContext.Create(fx.AppConnection);
        change(await context.Foods.SingleAsync(f => f.Id == foodId, ct));
        await context.SaveChangesAsync(ct);
    }

    public static async Task<JsonElement> Json(HttpResponseMessage res, CancellationToken ct) => await res.Content.ReadFromJsonAsync<JsonElement>(ct);
}

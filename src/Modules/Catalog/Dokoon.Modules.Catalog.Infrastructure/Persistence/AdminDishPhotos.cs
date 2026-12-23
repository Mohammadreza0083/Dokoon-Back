using Dokoon.Modules.Catalog.Application.Admin;
using Dokoon.Modules.Catalog.Domain.Menu;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence;

public sealed class AdminDishPhotos(CatalogDbContext db) : IAdminDishPhotos
{
    public async Task<(int Total, IReadOnlyList<AdminPhotoRow> Rows)> ListAsync(Guid? cityId, PhotoStatus status, int skip,
        int take, CancellationToken ct)
    {
        var restaurants = Restaurants(cityId);
        var photos = db.Foods.AsNoTracking().Where(food => food.DeletedAt == null && food.PhotoStatus == status
            && restaurants.Any(restaurant => restaurant.Id == food.RestaurantId));
        var total = await photos.CountAsync(ct);
        var page = photos.OrderByDescending(food => food.PhotoSubmittedAt ?? food.UpdatedAt)
            .ThenByDescending(food => food.Id).Skip(skip).Take(take);
        var rows = await page.Join(restaurants, food => food.RestaurantId, restaurant => restaurant.Id,
                (food, restaurant) => new { Food = food, Restaurant = restaurant })
            .OrderByDescending(row => row.Food.PhotoSubmittedAt ?? row.Food.UpdatedAt).ThenByDescending(row => row.Food.Id)
            .Select(row => new AdminPhotoRow(row.Food, row.Restaurant.Name, row.Restaurant.CityId, row.Restaurant.ManagerUserId))
            .ToArrayAsync(ct);
        return (total, rows);
    }

    public Task<AdminPhotoRow?> FindAsync(Guid foodId, Guid uploadId, Guid? cityId, bool track, CancellationToken ct)
    {
        var foods = track ? db.Foods : db.Foods.AsNoTracking();
        var match = foods.Where(food => food.Id == foodId && food.DeletedAt == null
            && (food.PendingPhotoUploadId == uploadId || food.ReviewedPhotoUploadId == uploadId));
        return WithRestaurant(match, Restaurants(cityId)).SingleOrDefaultAsync(ct);
    }

    private IQueryable<Restaurant> Restaurants(Guid? cityId)
        => db.Restaurants.AsNoTracking().Where(restaurant => restaurant.DeletedAt == null
            && (cityId == null || restaurant.CityId == cityId));

    private static IQueryable<AdminPhotoRow> WithRestaurant(IQueryable<Food> foods, IQueryable<Restaurant> restaurants)
        => foods.Join(restaurants, food => food.RestaurantId, restaurant => restaurant.Id,
            (food, restaurant) => new AdminPhotoRow(food, restaurant.Name, restaurant.CityId, restaurant.ManagerUserId));
}

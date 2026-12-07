namespace Dokoon.Modules.Customers.Domain.Favorites;

public sealed record FavoriteRestaurant(Guid UserId, Guid RestaurantId, DateTimeOffset CreatedAt);

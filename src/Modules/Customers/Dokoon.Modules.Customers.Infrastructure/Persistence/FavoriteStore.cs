using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Application.Specifications;
using Dokoon.Modules.Customers.Application.Favorites;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Customers.Domain.Favorites;
using Dokoon.Modules.Identity.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Customers.Infrastructure.Persistence;

internal sealed class FavoriteConfiguration : IEntityTypeConfiguration<FavoriteRestaurant>
{
    public void Configure(EntityTypeBuilder<FavoriteRestaurant> builder)
    {
        builder.ToTable("favorite_restaurants");
        builder.HasKey(f => new { f.UserId, f.RestaurantId });
        builder.HasIndex(f => new { f.UserId, f.CreatedAt, f.RestaurantId }).IsDescending(false, true, true);
    }
}

public sealed class FavoriteStore(CustomersDbContext db) : IFavoriteStore, IFavoriteRestaurants
{
    public Task<bool> IsSavedAsync(Guid userId, Guid restaurantId, CancellationToken ct)
        => db.Favorites.AnyAsync(f => f.UserId == userId && f.RestaurantId == restaurantId, ct);

    public Task<int> CountAsync(Guid userId, CancellationToken ct)
        => db.Favorites.CountAsync(f => f.UserId == userId, ct);

    public async Task RemoveAsync(Guid userId, Guid restaurantId, CancellationToken ct)
        => await db.Favorites.Where(f => f.UserId == userId && f.RestaurantId == restaurantId).ExecuteDeleteAsync(ct);

    public async Task<IReadOnlyList<FavoriteRestaurant>> CandidatesAsync(Guid userId, CursorPosition? after, CancellationToken ct)
        => await db.Favorites.AsNoTracking().Apply(new FavoriteCandidates(userId, after)).ToArrayAsync(ct);

    public void Add(FavoriteRestaurant favorite) => db.Favorites.Add(favorite);

    public async Task<IReadOnlySet<Guid>> FavoriteIdsAsync(Guid userId, IReadOnlyCollection<Guid> restaurantIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(restaurantIds);
        if (restaurantIds.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var ids = await db.Favorites.Where(f => f.UserId == userId && restaurantIds.Contains(f.RestaurantId))
            .Select(f => f.RestaurantId).ToArrayAsync(ct);
        return ids.ToHashSet();
    }

    private sealed class FavoriteCandidates : Specification<FavoriteRestaurant>
    {
        public FavoriteCandidates(Guid userId, CursorPosition? after)
        {
            Where(f => f.UserId == userId);
            if (after is { } cursor)
            {
                Where(f => f.CreatedAt < cursor.SortKey || (f.CreatedAt == cursor.SortKey && f.RestaurantId.CompareTo(cursor.Id) < 0));
            }

            OrderByDescending(f => f.CreatedAt);
            OrderByDescending(f => f.RestaurantId);
            Limit(FavoriteHandlers.Limit);
        }
    }
}

public sealed class DeleteCustomerFavorites(CustomersDbContext db) : IIntegrationEventConsumer<SubjectSuspended>
{
    public async Task HandleAsync(SubjectSuspended integrationEvent, CancellationToken ct)
    {
        if (integrationEvent.Reason == SuspensionReasons.AccountDeleted)
        {
            await db.Favorites.Where(f => f.UserId == integrationEvent.UserId).ExecuteDeleteAsync(ct);
        }
    }
}

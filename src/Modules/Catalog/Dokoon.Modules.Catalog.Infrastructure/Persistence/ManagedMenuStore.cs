using Dokoon.BuildingBlocks.Application.Specifications;
using Dokoon.Modules.Catalog.Application.Panel;
using Dokoon.Modules.Catalog.Domain.Menu;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence;

public sealed class ManagedMenuStore(CatalogDbContext db) : IManagedMenu
{
    public async Task<ManagedMenu> ReadAsync(Guid restaurantId, CancellationToken ct)
        => new(await db.Categories.AsNoTracking().Apply(new RestaurantCategories(restaurantId)).ToArrayAsync(ct),
            await db.Foods.AsNoTracking().Apply(new RestaurantMenu(restaurantId)).ToArrayAsync(ct));

    public async Task LockAsync(Guid restaurantId, CancellationToken ct)
        => await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"catalog-menu:" + restaurantId}, 0))", ct);

    public Task<int> CategoryCountAsync(Guid restaurantId, CancellationToken ct)
        => db.Categories.CountAsync(c => c.RestaurantId == restaurantId, ct);

    public Task<int> LiveFoodCountAsync(Guid restaurantId, CancellationToken ct)
        => db.Foods.CountAsync(f => f.RestaurantId == restaurantId && f.DeletedAt == null, ct);

    public async Task<int> NextSortAsync(Guid restaurantId, CancellationToken ct)
        => (await db.Categories.Where(c => c.RestaurantId == restaurantId).MaxAsync(c => (int?)c.Sort, ct) ?? 0) + 1;

    public Task<bool> HasLiveFoodsAsync(Guid restaurantId, Guid categoryId, CancellationToken ct)
        => db.Foods.AnyAsync(f => f.RestaurantId == restaurantId && f.CategoryId == categoryId && f.DeletedAt == null, ct);

    public Task<MenuCategory?> FindCategoryAsync(Guid restaurantId, Guid id, CancellationToken ct)
        => db.Categories.Apply(new OwnedCategory(restaurantId, id)).SingleOrDefaultAsync(ct);

    public Task<Food?> FindFoodAsync(Guid restaurantId, Guid id, CancellationToken ct)
        => db.Foods.Apply(new OwnedFood(restaurantId, id)).SingleOrDefaultAsync(ct);

    public void Add(MenuCategory category) => db.Categories.Add(category);
    public void Add(Food food) => db.Foods.Add(food);
    public void Remove(MenuCategory category) => db.Categories.Remove(category);

    private sealed class OwnedCategory : Specification<MenuCategory>
    {
        public OwnedCategory(Guid restaurantId, Guid id) => Where(c => c.RestaurantId == restaurantId && c.Id == id);
    }

    private sealed class OwnedFood : Specification<Food>
    {
        public OwnedFood(Guid restaurantId, Guid id) => Where(f => f.RestaurantId == restaurantId && f.Id == id && f.DeletedAt == null);
    }
}

public sealed partial class ExpiredDiscountSweeper(IServiceScopeFactory scopes, TimeProvider clock, ILogger<ExpiredDiscountSweeper> logger)
    : BackgroundService
{
    private const int BatchSize = 200;
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await SweepAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                SweepFailed(logger);
            }
        }
    }

    private async Task SweepAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        var now = clock.GetUtcNow();
        while (await db.Database.ExecuteSqlAsync($"""
            WITH expired AS (
                SELECT id FROM catalog.foods WHERE discount_ends_at <= {now}
                ORDER BY discount_ends_at, id LIMIT {BatchSize} FOR UPDATE SKIP LOCKED
            )
            UPDATE catalog.foods f
            SET discount_price = NULL, discount_label = NULL, discount_ends_at = NULL, updated_at = {now}
            FROM expired WHERE expired.id = f.id
            """, ct) == BatchSize)
        {
            ct.ThrowIfCancellationRequested();
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The expired food discount sweep failed")]
    private static partial void SweepFailed(ILogger logger);
}

using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Reviews.Application;
using Dokoon.Modules.Reviews.Application.Abstractions;
using Dokoon.Modules.Reviews.Domain;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Dokoon.Modules.Reviews.Infrastructure.Persistence;

public sealed class AdminReviews(ReviewsDbContext db, IRestaurantCatalog catalog, ReviewStore store,
    IReviewSettings settings, IMemoryCache cache) : IAdminReviews
{
    private async Task<IQueryable<FoodReview>> ScopedAsync(Guid? cityId, CancellationToken ct)
    {
        var query = db.FoodReviews.AsNoTracking();
        if (cityId is null) return query;
        var ids = await catalog.RestaurantsInCityAsync(cityId.Value, ct);
        return query.Where(x => ids.Contains(x.RestaurantId));
    }

    public async Task<QueuePage> ListAsync(ReviewQueueQuery request, Guid? cityId, CancellationToken ct)
    {
        var query = await ScopedAsync(cityId, ct);
        if (request.Status is not null)
        {
            var status = Enum.Parse<ReviewStatus>(request.Status, true);
            query = query.Where(r => r.Status == status);
        }

        if (ReviewCursor.TryDecode(request.Cursor, out var cursor))
        {
            query = query.Where(r => r.CreatedAt < cursor.SortKey || (r.CreatedAt == cursor.SortKey && r.Id.CompareTo(cursor.Id) < 0));
        }

        var rows = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(request.Limit + 1).ToArrayAsync(ct);
        var items = rows.Take(request.Limit).Select(r => new QueueItem(r.Id, r.RestaurantId, r.Stars, r.Text ?? string.Empty,
            r.CreatedAt, r.Status.ToString().ToLowerInvariant())).ToArray();
        return new QueuePage(items, rows.Length > request.Limit ? CursorCodec.Encode(new(items[^1].SubmittedAt, items[^1].Id)) : null);
    }

    public async Task<Result> DecideAsync(DecideReview request, Guid? cityId, CancellationToken ct)
    {
        var query = await ScopedAsync(cityId, ct);
        if (!await query.AnyAsync(r => r.Id == request.Id, ct)) return CommonErrors.NotFound;
        var status = request.Decision switch
        {
            "approve" => ReviewStatus.Approved,
            "reject" => ReviewStatus.Rejected,
            "remove" => ReviewStatus.Removed,
            _ => ReviewStatus.Pending,
        };
        if (status == ReviewStatus.Pending) return CommonErrors.BadRequest;
        return await store.ModerateAsync(request.Id, status, request.ActorUserId, request.Reason, ct);
    }

    public async Task<ModerationDto> GetAsync(CancellationToken ct)
        => new(await settings.AutoApproveAsync(ct), await db.BannedTerms.OrderBy(b => b.Term).Select(b => b.Term).ToArrayAsync(ct));

    public async Task<ModerationDto> ReplaceAsync(ModerationDto input, CancellationToken ct)
    {
        await db.Database.ExecuteSqlRawAsync("LOCK TABLE reviews.banned_terms IN EXCLUSIVE MODE", ct);
        await db.BannedTerms.ExecuteDeleteAsync(ct);
        db.BannedTerms.AddRange(input.BannedWords.Select(word => new BannedTerm(word)));
        var config = await db.Settings.SingleOrDefaultAsync(ct);
        if (config is null) db.Settings.Add(new ModerationSettings(1, input.AutoApproveDeliveredOrders));
        else db.Entry(config).CurrentValues.SetValues(new ModerationSettings(1, input.AutoApproveDeliveredOrders));
        await db.SaveChangesAsync(ct);
        cache.Remove(BannedTermsCache.CacheKey);
        return input;
    }
}

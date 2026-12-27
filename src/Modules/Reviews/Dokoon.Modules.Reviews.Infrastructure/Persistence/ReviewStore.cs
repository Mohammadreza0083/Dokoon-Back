using System.Data;
using System.Text.Json;
using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.Modules.Reviews.Application;
using Dokoon.Modules.Reviews.Application.Abstractions;
using Dokoon.Modules.Reviews.Contracts;
using Dokoon.Modules.Reviews.Domain;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Dokoon.Modules.Reviews.Infrastructure.Persistence;

public sealed class ReviewStore(ReviewsDbContext db, TimeProvider clock) : IReviewStore, IReviewModerationStore
{
    public async Task<Result> AddAsync(FoodReview review, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(review);
        // The command's unit of work owns the transaction and commits the stats and outbox.
        db.FoodReviews.Add(review);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ix_food_reviews_user_id_food_id" })
        {
            db.Entry(review).State = EntityState.Detached;
            return ReviewErrors.AlreadyReviewed;
        }

        if (review.Status == ReviewStatus.Approved)
        {
            await ChangeStatsAsync(review, 1, ct);
        }

        return Result.Success();
    }

    public async Task<ReviewPageDto> PageAsync(Guid foodId, CursorPosition? cursor, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var stats = await db.FoodReviewStats.AsNoTracking().SingleOrDefaultAsync(row => row.FoodId == foodId, ct);
        var query = db.FoodReviews.AsNoTracking().Where(row => row.FoodId == foodId && row.Status == ReviewStatus.Approved);
        if (cursor is { } position)
        {
            query = query.Where(row => row.CreatedAt < position.SortKey
                || (row.CreatedAt == position.SortKey && row.Id.CompareTo(position.Id) < 0));
        }

        var items = await query.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id)
            .Take(ReviewCursor.PageSize + 1)
            .Select(row => new ReviewDto(row.Id, row.AuthorName, row.Stars, row.Text ?? string.Empty, row.CreatedAt))
            .ToArrayAsync(ct);
        await transaction.CommitAsync(ct);
        var page = items.Take(ReviewCursor.PageSize).ToArray();
        var nextCursor = items.Length > ReviewCursor.PageSize ? ReviewCursor.Encode(page[^1]) : null;
        return new ReviewPageDto(stats?.Average ?? 0, stats?.Count ?? 0, stats?.Distribution ?? [0, 0, 0, 0, 0], page, nextCursor);
    }

    public Task<Result> ChangeStatusAsync(Guid reviewId, ReviewStatus status, CancellationToken ct)
        => ModerateAsync(reviewId, status, null, string.Empty, ct);

    public async Task<Result> ModerateAsync(Guid reviewId, ReviewStatus status, Guid? actor, string reason, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // The locked query must materialize the current row even when the scope is reused.
        if (db.FoodReviews.Local.FindEntry(reviewId) is { } trackedReview)
        {
            trackedReview.State = EntityState.Detached;
        }

        var review = await db.FoodReviews.FromSql(
            $"SELECT * FROM reviews.food_reviews WHERE id = {reviewId} FOR UPDATE").SingleOrDefaultAsync(ct);
        if (review is null)
        {
            return ReviewErrors.ReviewNotFound;
        }

        var wasApproved = review.Status == ReviewStatus.Approved;
        switch (status)
        {
            case ReviewStatus.Approved: review.Approve(); break;
            case ReviewStatus.Rejected: review.Reject(); break;
            case ReviewStatus.Removed: review.Remove(); break;
            default: throw new ArgumentOutOfRangeException(nameof(status));
        }

        if (actor is { } actorId) db.Decisions.Add(new(Ids.New(), reviewId, actorId, reason, status, clock.GetUtcNow()));
        var isApproved = review.Status == ReviewStatus.Approved;
        if (wasApproved != isApproved)
        {
            await ChangeStatsAsync(review, isApproved ? 1 : -1, ct);
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Result.Success();
    }

    private async Task ChangeStatsAsync(FoodReview review, int delta, CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO reviews.food_review_stats (food_id, count, sum, s1, s2, s3, s4, s5, revision) VALUES ({review.FoodId}, 0, 0, 0, 0, 0, 0, 0, 0) ON CONFLICT (food_id) DO NOTHING", ct);
        if (db.FoodReviewStats.Local.FindEntry(review.FoodId) is { } trackedStats)
        {
            trackedStats.State = EntityState.Detached;
        }

        var stats = await db.FoodReviewStats.FromSql(
            $"SELECT * FROM reviews.food_review_stats WHERE food_id = {review.FoodId} FOR UPDATE").SingleAsync(ct);
        stats.Apply(review.Stars, delta);
        var changed = new FoodRatingChanged(Ids.New(), clock.GetUtcNow(), review.FoodId, stats.Average, stats.Count)
        {
            Revision = stats.Revision,
        };
        db.Set<OutboxMessage>().Add(new OutboxMessage
        {
            Id = changed.EventId,
            Type = OutboxMessage.TypeNameOf(typeof(FoodRatingChanged)),
            Payload = JsonSerializer.Serialize(changed),
            OccurredAt = changed.OccurredAt,
        });
    }
}

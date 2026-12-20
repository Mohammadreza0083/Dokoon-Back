using System.Net;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Catalog;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.Modules.Reviews.Application.Abstractions;
using Dokoon.Modules.Reviews.Contracts;
using Dokoon.Modules.Reviews.Domain;
using Dokoon.Modules.Reviews.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Reviews;

public sealed class FoodRatingProjectionTests(ApiStackFixture fixture) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task Projects_ratings_to_food_and_menu_and_ignores_duplicate_delivery()
    {
        var ct = TestContext.Current.CancellationToken;
        var data = new OrderingTestData(fixture);
        var checkout = await data.CheckoutAsync(ct);
        var phone = ApiStackFixture.NewPhone();
        using var second = await fixture.SignedInAsync(phone: phone);
        var secondUser = await data.Catalog.UserIdOfAsync(phone, ct);
        await SubmitReviewTests.DeliverAsync(fixture, checkout, ct);
        await SubmitReviewTests.DeliverAsync(fixture, checkout with { CustomerId = secondUser }, ct);
        using var firstPost = await SubmitReviewTests.SubmitAsync(checkout.Customer, checkout.FoodId, 5, null, ct);
        firstPost.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var secondPost = await SubmitReviewTests.SubmitAsync(second, checkout.FoodId, 3, null, ct);
        secondPost.StatusCode.ShouldBe(HttpStatusCode.Created);
        await WaitForRatingsAsync(second, checkout, 2, 4, ct);

        await using var reviews = ReviewsDbContext.Create(fixture.AppConnection);
        var payloads = await reviews.Set<OutboxMessage>().Select(m => m.Payload).ToArrayAsync(ct);
        var firstEvent = payloads.Select(p => JsonSerializer.Deserialize<FoodRatingChanged>(p))
            .Single(e => e?.FoodId == checkout.FoodId && e.Count == 1)!;
        await using var scope = fixture.Api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IIntegrationEventConsumer<FoodRatingChanged>>().HandleAsync(firstEvent, ct);
        // A delayed delivery with a distinct message id must also leave the newer snapshot intact.
        await scope.ServiceProvider.GetRequiredService<IIntegrationEventConsumer<FoodRatingChanged>>()
            .HandleAsync(firstEvent with { EventId = Ids.New() }, ct);
        (await ReadFoodAsync(second, checkout, ct)).GetProperty("reviews").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task Moderation_changes_the_public_rating_when_approved_membership_changes()
    {
        var ct = TestContext.Current.CancellationToken;
        var checkout = await new OrderingTestData(fixture).CheckoutAsync(ct);
        await SubmitReviewTests.DeliverAsync(fixture, checkout, ct);
        using var posted = await SubmitReviewTests.SubmitAsync(checkout.Customer, checkout.FoodId, 3, "Call 0912-345-6789", ct);
        posted.StatusCode.ShouldBe(HttpStatusCode.Created);

        await using var db = ReviewsDbContext.Create(fixture.AppConnection);
        var reviewId = await db.FoodReviews.Where(review => review.FoodId == checkout.FoodId).Select(review => review.Id).SingleAsync(ct);
        await using (var scope = fixture.Api.Services.CreateAsyncScope())
        {
            var moderation = scope.ServiceProvider.GetRequiredService<IReviewModerationStore>();
            (await moderation.ChangeStatusAsync(reviewId, ReviewStatus.Approved, ct)).IsSuccess.ShouldBeTrue();
            (await moderation.ChangeStatusAsync(reviewId, ReviewStatus.Approved, ct)).IsSuccess.ShouldBeTrue();
        }
        await WaitForRatingsAsync(checkout.Customer, checkout, 1, 3, ct);

        await using (var scope = fixture.Api.Services.CreateAsyncScope())
        {
            var moderation = scope.ServiceProvider.GetRequiredService<IReviewModerationStore>();
            (await moderation.ChangeStatusAsync(reviewId, ReviewStatus.Removed, ct)).IsSuccess.ShouldBeTrue();
        }
        await WaitForRatingsAsync(checkout.Customer, checkout, 0, 0, ct);
    }

    [Fact]
    public async Task Moderation_uses_current_status_and_stats_when_a_scope_is_reused()
    {
        var ct = TestContext.Current.CancellationToken;
        var checkout = await new OrderingTestData(fixture).CheckoutAsync(ct);
        await SubmitReviewTests.DeliverAsync(fixture, checkout, ct);
        using var posted = await SubmitReviewTests.SubmitAsync(checkout.Customer, checkout.FoodId, 3, "Call 0912-345-6789", ct);
        posted.StatusCode.ShouldBe(HttpStatusCode.Created);

        await using var db = ReviewsDbContext.Create(fixture.AppConnection);
        var reviewId = await db.FoodReviews.Where(review => review.FoodId == checkout.FoodId)
            .Select(review => review.Id).SingleAsync(ct);
        await using var firstScope = fixture.Api.Services.CreateAsyncScope();
        var firstStore = firstScope.ServiceProvider.GetRequiredService<IReviewModerationStore>();
        (await firstStore.ChangeStatusAsync(reviewId, ReviewStatus.Approved, ct)).IsSuccess.ShouldBeTrue();

        await using (var secondScope = fixture.Api.Services.CreateAsyncScope())
        {
            var secondStore = secondScope.ServiceProvider.GetRequiredService<IReviewModerationStore>();
            (await secondStore.ChangeStatusAsync(reviewId, ReviewStatus.Rejected, ct)).IsSuccess.ShouldBeTrue();
        }

        (await firstStore.ChangeStatusAsync(reviewId, ReviewStatus.Approved, ct)).IsSuccess.ShouldBeTrue();

        var review = await db.FoodReviews.AsNoTracking().SingleAsync(row => row.Id == reviewId, ct);
        review.Status.ShouldBe(ReviewStatus.Approved);
        var stats = await db.FoodReviewStats.AsNoTracking().SingleAsync(row => row.FoodId == checkout.FoodId, ct);
        stats.Count.ShouldBe(1);
        stats.Revision.ShouldBe(3);
    }

    internal static async Task WaitForRatingsAsync(HttpClient client, CheckoutFixture checkout, int count, double? rating, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        while (true)
        {
            var food = await ReadFoodAsync(client, checkout, timeout.Token);
            if (food.GetProperty("reviews").GetInt32() == count)
            {
                if (rating is { } expected)
                {
                    food.GetProperty("rating").GetDouble().ShouldBe(expected);
                }

                using var menu = await client.GetAsync($"/v1/restaurants/{checkout.Restaurant.Id}/menu", timeout.Token);
                menu.EnsureSuccessStatusCode();
                var categories = await CatalogTestData.Json(menu, timeout.Token);
                var menuFood = categories.EnumerateArray().SelectMany(category => category.GetProperty("foods").EnumerateArray())
                    .Single(item => item.GetProperty("id").GetGuid() == checkout.FoodId);
                menuFood.GetProperty("reviews").GetInt32().ShouldBe(count);
                menuFood.GetProperty("rating").GetDouble().ShouldBe(food.GetProperty("rating").GetDouble());
                return;
            }

            await Task.Delay(50, timeout.Token);
        }
    }

    private static async Task<JsonElement> ReadFoodAsync(HttpClient client, CheckoutFixture checkout, CancellationToken ct)
    {
        using var response = await client.GetAsync($"/v1/foods/{checkout.FoodId}", ct);
        response.EnsureSuccessStatusCode();
        return await CatalogTestData.Json(response, ct);
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Catalog;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Modules.Reviews.Domain;
using Dokoon.Modules.Reviews.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Api.IntegrationTests.Reviews;

public sealed class FoodReviewsPageTests(ApiStackFixture fixture) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task Guest_can_page_approved_reviews_with_stable_order_and_public_fields()
    {
        var ct = TestContext.Current.CancellationToken;
        var checkout = await new OrderingTestData(fixture).CheckoutAsync(ct);
        using var profile = await checkout.Customer.PatchAsJsonAsync("/v1/me", new { name = "Sara Example" }, ct);
        profile.EnsureSuccessStatusCode();
        await SubmitReviewTests.DeliverAsync(fixture, checkout, ct);
        using var created = await SubmitReviewTests.SubmitAsync(checkout.Customer, checkout.FoodId, 5, " ", ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);

        var earlier = DateTimeOffset.UnixEpoch.AddDays(20_000);
        await using var db = ReviewsDbContext.Create(fixture.AppConnection);
        var seeded = Enumerable.Range(0, 24).Select(index =>
            FoodReview.Submit(checkout.FoodId, checkout.Restaurant.Id, Ids.New(), "Pat", 2 + index % 4, "Great",
                new ReviewFlags(false, false, false), true, earlier.AddMinutes(index / 2))).ToArray();
        var stats = await db.FoodReviewStats.SingleAsync(row => row.FoodId == checkout.FoodId, ct);
        foreach (var review in seeded)
        {
            stats.Apply(review.Stars, 1);
        }

        db.FoodReviews.AddRange(seeded);
        db.FoodReviews.Add(FoodReview.Submit(checkout.FoodId, checkout.Restaurant.Id, Ids.New(), "Hidden", 1,
            "Unmoderated", new ReviewFlags(false, true, false), true, earlier));
        await db.SaveChangesAsync(ct);

        using var guest = fixture.Api.Client();
        var path = SubmitReviewTests.Path(checkout.FoodId);
        using var first = await guest.GetAsync(path, ct);
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = await CatalogTestData.Json(first, ct);
        AssertStats(page);
        page.EnumerateObject().Select(p => p.Name).Order().ShouldBe(new[] { "average", "count", "distribution", "items", "nextCursor" });
        var items = page.GetProperty("items").EnumerateArray().ToArray();
        items.Length.ShouldBe(20);
        items[0].EnumerateObject().Select(p => p.Name).Order().ShouldBe(new[] { "createdAt", "id", "stars", "text", "userName" });
        items[0].GetProperty("userName").GetString().ShouldBe("Sara");
        items[0].GetProperty("text").GetString().ShouldBeEmpty();
        var cursor = page.GetProperty("nextCursor").GetString();
        cursor.ShouldNotBeNullOrEmpty();

        using var second = await guest.GetAsync(path + "?cursor=" + Uri.EscapeDataString(cursor), ct);
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        var next = await CatalogTestData.Json(second, ct);
        AssertStats(next);
        var tail = next.GetProperty("items").EnumerateArray().ToArray();
        tail.Length.ShouldBe(5);
        next.GetProperty("nextCursor").GetString().ShouldBeNull();
        items.Skip(1).Concat(tail).Select(item => item.GetProperty("id").GetGuid())
            .ShouldBe(seeded.OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id).Select(item => item.Id));

        using var bad = await guest.GetAsync(path + "?cursor=invalid", ct);
        await OrderingTestData.ErrorAsync(bad, HttpStatusCode.BadRequest, "VALIDATION_FAILED", ct);
        using var missing = await guest.GetAsync(SubmitReviewTests.Path(Ids.New()), ct);
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static void AssertStats(JsonElement page)
    {
        page.GetProperty("count").GetInt32().ShouldBe(25);
        page.GetProperty("average").GetDouble().ShouldBe(3.6);
        page.GetProperty("distribution").EnumerateArray().Select(bucket => bucket.GetInt32())
            .ShouldBe(new[] { 7, 6, 6, 6, 0 });
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Payments;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Reviews.Application.Abstractions;
using Dokoon.Modules.Reviews.Domain;
using Dokoon.Modules.Reviews.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Reviews;

public sealed class AdminReviewEndpointTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task Moderation_requires_explicit_scope_and_records_actor_reason_and_stats_once()
    {
        var ct = TestContext.Current.CancellationToken;
        var (admin, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, ct, "reviews.manage");
        using var original = admin;
        const string path = "/v1/admin/reviews";
        using var denied = await original.GetAsync(path, ct);
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        await using var app = fx.Api.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
            s.AddSingleton<IAdminCityScope>(new GlobalAssignment())));
        using var scoped = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        scoped.DefaultRequestHeaders.Authorization = original.DefaultRequestHeaders.Authorization;
        await using var db = ReviewsDbContext.Create(fx.AppConnection);
        var review = FoodReview.Submit(Ids.New(), Ids.New(), Ids.New(), "Pat", 4, "Example",
            new ReviewFlags(false, false, false), false, TimeProvider.System.GetUtcNow());
        db.FoodReviews.Add(review);
        await db.SaveChangesAsync(ct);
        var page = await scoped.GetFromJsonAsync<JsonElement>($"{path}?status=pending", ct);
        page.GetProperty("items").EnumerateArray().Any(x => x.GetProperty("id").GetGuid() == review.Id).ShouldBeTrue();
        scoped.DefaultRequestHeaders.Add("Idempotency-Key", Ids.New().ToString());
        var body = new { decision = "approve", reason = "Reviewed" };
        for (var index = 0; index < 2; index++)
        {
            using var response = await scoped.PostAsJsonAsync($"{path}/{review.Id}/decision", body, ct);
            response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }
        (await db.Decisions.CountAsync(x => x.ReviewId == review.Id && x.Reason == "Reviewed", ct)).ShouldBe(1);
        (await db.FoodReviewStats.SingleAsync(x => x.FoodId == review.FoodId, ct)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Banned_terms_reflect_database_updates_committed_between_reads()
    {
        var ct = TestContext.Current.CancellationToken;
        const string term = "moderation test term";
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var reader = scope.ServiceProvider.GetRequiredService<IBannedTerms>();
        (await reader.GetAsync(ct)).ShouldNotContain(term);

        await using var writer = ReviewsDbContext.Create(fx.AppConnection);
        var added = new BannedTerm(term);
        writer.BannedTerms.Add(added);
        await writer.SaveChangesAsync(ct);
        try
        {
            (await reader.GetAsync(ct)).ShouldContain(term);
        }
        finally
        {
            writer.BannedTerms.Remove(added);
            await writer.SaveChangesAsync(CancellationToken.None);
        }
    }

    private sealed class GlobalAssignment : IAdminCityScope
    {
        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new(null));
    }
}

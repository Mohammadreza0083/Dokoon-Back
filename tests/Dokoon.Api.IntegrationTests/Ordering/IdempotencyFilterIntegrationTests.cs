using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Dokoon.BuildingBlocks.Application.Idempotency;
using Dokoon.BuildingBlocks.Infrastructure.Idempotency;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class IdempotencyFilterIntegrationTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task Matching_retries_replay_only_for_the_same_user_and_payload()
    {
        var ct = TestContext.Current.CancellationToken;
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddScoped(_ => PlatformDbContext.Create(fx.AppConnection));
        builder.Services.AddScoped<IIdempotencyStore>(sp => new IdempotencyStore(sp.GetRequiredService<PlatformDbContext>(), TimeProvider.System));
        await using var app = builder.Build();
        app.Use((context, next) =>
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, context.Request.Headers["X-Test-User"].ToString())], "fixture"));
            return next(context);
        });
        var executions = 0;
        var transientAttempts = 0;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        app.MapPost("/test-orders", async Task<IResult> (Draft draft, CancellationToken cancellationToken) =>
        {
            if (draft.Quantity == 3)
            {
                entered.TrySetResult();
                await release.Task.WaitAsync(cancellationToken);
            }
            var sequence = Interlocked.Increment(ref executions);
            if (draft.Quantity == 4 && Interlocked.Increment(ref transientAttempts) == 1)
            {
                return TypedResults.StatusCode(StatusCodes.Status503ServiceUnavailable);
            }

            return TypedResults.Created("/test-orders/1", new { sequence, draft.Quantity });
        }).RequireIdempotencyKey();
        await app.StartAsync(ct);
        using var client = app.GetTestClient();
        var key = Ids.New().ToString();
        var firstUser = Ids.New();

        using var first = await SendAsync(firstUser, 1);
        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var replay = await SendAsync(firstUser, 1);
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        replay.Headers.GetValues("Idempotent-Replayed").ShouldBe(["true"]);
        (await replay.Content.ReadAsStringAsync(ct)).ShouldBe(await first.Content.ReadAsStringAsync(ct));
        using var changed = await SendAsync(firstUser, 2);
        changed.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        using var other = await SendAsync(Ids.New(), 1);
        other.StatusCode.ShouldBe(HttpStatusCode.Created);
        executions.ShouldBe(2);
        await using var db = PlatformDbContext.Create(fx.AppConnection);
        (await db.IdempotencyKeys.CountAsync(row => row.Key == key, ct)).ShouldBe(2);

        var raceKey = Ids.New().ToString();
        var firstInRace = SendAsync(firstUser, 3, raceKey);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
            using var duplicate = await SendAsync(firstUser, 3, raceKey).WaitAsync(TimeSpan.FromSeconds(10), ct);
            duplicate.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await duplicate.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(ct))
                .GetProperty("code").GetString().ShouldBe("IDEMPOTENCY_IN_PROGRESS");
        }
        finally
        {
            release.TrySetResult();
        }

        using var winner = await firstInRace;
        winner.StatusCode.ShouldBe(HttpStatusCode.Created);
        executions.ShouldBe(3);

        var retryKey = Ids.New().ToString();
        using var unavailable = await SendAsync(firstUser, 4, retryKey);
        unavailable.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        executions.ShouldBe(4);

        using var retried = await SendAsync(firstUser, 4, retryKey);
        retried.StatusCode.ShouldBe(HttpStatusCode.Created);
        executions.ShouldBe(5);

        async Task<HttpResponseMessage> SendAsync(Guid user, int quantity, string? requestKey = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/test-orders") { Content = JsonContent.Create(new Draft(quantity)) };
            request.Headers.Add("X-Test-User", user.ToString());
            request.Headers.Add("Idempotency-Key", requestKey ?? key);
            return await client.SendAsync(request, ct);
        }
    }

    public sealed record Draft(int Quantity);
}

using Dokoon.BuildingBlocks.Application.Idempotency;
using Dokoon.BuildingBlocks.Infrastructure.Idempotency;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class IdempotencyTests(PostgresFixture db) : IAsyncLifetime
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 28, 0, 0, 0, TimeSpan.Zero));
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await using var owner = PlatformDbContext.Create(db.Owner);
        await owner.Database.MigrateAsync(Ct); // real migration, run as owner
    }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private IdempotencyStore Store() => new(PlatformDbContext.Create(db.App), _clock);

    [Fact]
    public async Task First_call_starts_then_same_request_replays_stored_response()
    {
        var key = Ids.New().ToString();
        (await Store().BeginAsync("orders:user-1", key, "hash-a", Ct)).ShouldBeOfType<IdempotencyBegin.Started>();
        await Store().CompleteAsync("orders:user-1", key, 201, "{\"id\":\"o1\"}", Ct);

        var replay = (await Store().BeginAsync("orders:user-1", key, "hash-a", Ct)).ShouldBeOfType<IdempotencyBegin.Replay>();
        replay.StatusCode.ShouldBe(201);
        replay.Body.ShouldBe("{\"id\":\"o1\"}");
    }

    [Fact]
    public async Task A_released_claim_can_start_again()
    {
        const string scope = "orders:user-1";
        var key = Ids.New().ToString();
        await using var context = PlatformDbContext.Create(db.App);
        var store = new IdempotencyStore(context, _clock);
        (await store.BeginAsync(scope, key, "hash-a", Ct)).ShouldBeOfType<IdempotencyBegin.Started>();

        await store.ReleaseAsync(scope, key, Ct);

        (await store.BeginAsync(scope, key, "hash-a", Ct)).ShouldBeOfType<IdempotencyBegin.Started>();
    }

    [Fact]
    public async Task Release_preserves_a_completed_response()
    {
        const string scope = "orders:user-1";
        const string response = "{\"id\":\"o1\"}";
        var key = Ids.New().ToString();
        await using var context = PlatformDbContext.Create(db.App);
        var store = new IdempotencyStore(context, _clock);
        (await store.BeginAsync(scope, key, "hash-a", Ct)).ShouldBeOfType<IdempotencyBegin.Started>();
        await store.CompleteAsync(scope, key, 201, response, Ct);

        await store.ReleaseAsync(scope, key, Ct);

        var replay = (await store.BeginAsync(scope, key, "hash-a", Ct)).ShouldBeOfType<IdempotencyBegin.Replay>();
        replay.StatusCode.ShouldBe(201);
        replay.Body.ShouldBe(response);
    }

    [Fact]
    public async Task Same_key_with_different_body_is_a_mismatch()
    {
        var key = Ids.New().ToString();
        await Store().BeginAsync("orders:user-1", key, "hash-a", Ct);
        (await Store().BeginAsync("orders:user-1", key, "hash-b", Ct)).ShouldBeOfType<IdempotencyBegin.Mismatch>();
    }

    [Fact]
    public async Task Concurrent_duplicate_before_completion_is_in_progress()
    {
        var key = Ids.New().ToString();
        await Store().BeginAsync("orders:user-1", key, "hash-a", Ct);
        (await Store().BeginAsync("orders:user-1", key, "hash-a", Ct)).ShouldBeOfType<IdempotencyBegin.InProgress>();
    }

    [Fact]
    public async Task Keys_are_scoped_per_caller()
    {
        var key = Ids.New().ToString();
        await Store().BeginAsync("orders:user-1", key, "hash-a", Ct);
        (await Store().BeginAsync("orders:user-2", key, "hash-a", Ct)).ShouldBeOfType<IdempotencyBegin.Started>();
    }

    [Fact]
    public async Task Expired_key_starts_fresh()
    {
        var key = Ids.New().ToString();
        await Store().BeginAsync("orders:user-1", key, "hash-a", Ct);
        _clock.Advance(IdempotencyStore.Lifetime + TimeSpan.FromSeconds(1));
        (await Store().BeginAsync("orders:user-1", key, "hash-b", Ct)).ShouldBeOfType<IdempotencyBegin.Started>();
    }
}

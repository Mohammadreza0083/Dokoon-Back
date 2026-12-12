using Dokoon.BuildingBlocks.Application.Idempotency;
using Dokoon.BuildingBlocks.Infrastructure.Idempotency;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;

/// <summary>A claim is a lease, not a lock for a day: an abandoned request must not block retries.</summary>
[Collection(nameof(PostgresCollection))]
public sealed class IdempotencyLeaseTests(PostgresFixture db) : IAsyncLifetime
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 28, 0, 0, 0, TimeSpan.Zero));
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await using var owner = PlatformDbContext.Create(db.Owner);
        await owner.Database.MigrateAsync(Ct);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private IdempotencyStore Store() => new(PlatformDbContext.Create(db.App), _clock);

    [Fact]
    public async Task An_unfinished_claim_can_be_taken_over_after_its_lease()
    {
        const string scope = "orders:user-1";
        var key = Ids.New().ToString();
        (await Store().BeginAsync(scope, key, "hash-a", Ct)).ShouldBeOfType<IdempotencyBegin.Started>();

        _clock.Advance(IdempotencyStore.Lease - TimeSpan.FromSeconds(1));
        (await Store().BeginAsync(scope, key, "hash-a", Ct)).ShouldBeOfType<IdempotencyBegin.InProgress>();

        _clock.Advance(TimeSpan.FromSeconds(2));
        (await Store().BeginAsync(scope, key, "hash-a", Ct)).ShouldBeOfType<IdempotencyBegin.Started>();
    }

    [Fact]
    public async Task A_completed_response_is_replayed_with_its_location_even_after_the_lease()
    {
        const string scope = "orders:user-1";
        var key = Ids.New().ToString();
        (await Store().BeginAsync(scope, key, "hash-a", Ct)).ShouldBeOfType<IdempotencyBegin.Started>();
        await Store().CompleteAsync(scope, key, 201, "{\"id\":\"o1\"}", Ct, "/v1/orders/o1");

        _clock.Advance(IdempotencyStore.Lease + TimeSpan.FromSeconds(1));
        var replay = (await Store().BeginAsync(scope, key, "hash-a", Ct)).ShouldBeOfType<IdempotencyBegin.Replay>();

        replay.StatusCode.ShouldBe(201);
        replay.Body.ShouldBe("{\"id\":\"o1\"}");
        replay.Location.ShouldBe("/v1/orders/o1");
    }

    [Fact]
    public async Task A_different_payload_still_mismatches_while_leased()
    {
        const string scope = "orders:user-1";
        var key = Ids.New().ToString();
        await Store().BeginAsync(scope, key, "hash-a", Ct);

        (await Store().BeginAsync(scope, key, "hash-b", Ct)).ShouldBeOfType<IdempotencyBegin.Mismatch>();
    }
}

using Dokoon.BuildingBlocks.Infrastructure.Inbox;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class OutboxInboxTests(PostgresFixture db) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await TestSchema.EnsureAsync(db.Owner, Ct);
        await using var owner = TestDbContext.Create(db.Owner);
        await owner.Database.ExecuteSqlRawAsync("DELETE FROM testmod.outbox_messages; DELETE FROM testmod.inbox_messages;", Ct);
    }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static TestOrder NewOrder(string name = "Sara")
    {
        var o = new TestOrder(Ids.New(), name, DateTimeOffset.UtcNow, new Point(51.4, 35.7) { SRID = 4326 });
        o.Place();
        return o;
    }

    [Fact]
    public async Task Domain_events_become_outbox_rows_in_the_same_save()
    {
        await using var ctx = TestDbContext.Create(db.App);
        var order = NewOrder();
        ctx.Orders.Add(order);
        await ctx.SaveChangesAsync(Ct);

        order.DomainEvents.ShouldBeEmpty();
        var row = await ctx.Set<OutboxMessage>().SingleAsync(Ct);
        row.Type.ShouldContain(nameof(TestOrderPlaced));
        row.Payload.ShouldContain("Sara");
        row.ProcessedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Rolled_back_transaction_leaves_no_outbox_row()
    {
        await using (var ctx = TestDbContext.Create(db.App))
        {
            await using var tx = await ctx.Database.BeginTransactionAsync(Ct);
            ctx.Orders.Add(NewOrder());
            await ctx.SaveChangesAsync(Ct);
            await tx.RollbackAsync(Ct);
        }
        await using var check = TestDbContext.Create(db.App);
        (await check.Set<OutboxMessage>().CountAsync(Ct)).ShouldBe(0);
    }

    [Fact]
    public async Task Processor_publishes_and_marks_processed()
    {
        await using (var ctx = TestDbContext.Create(db.App)) { ctx.Orders.Add(NewOrder()); await ctx.SaveChangesAsync(Ct); }
        var publisher = Substitute.For<IOutboxPublisher>();

        await using var db2 = TestDbContext.Create(db.App);
        (await new OutboxProcessor<TestDbContext>(db2, publisher, new FakeTimeProvider()).ProcessBatchAsync(10, Ct)).ShouldBe(1);

        await publisher.Received(1).PublishAsync(Arg.Is<IDomainEvent>(e => e is TestOrderPlaced), Arg.Any<CancellationToken>());
        (await db2.Set<OutboxMessage>().AsNoTracking().SingleAsync(Ct)).ProcessedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task Failed_publish_records_attempt_and_error()
    {
        await using (var ctx = TestDbContext.Create(db.App)) { ctx.Orders.Add(NewOrder()); await ctx.SaveChangesAsync(Ct); }
        var publisher = Substitute.For<IOutboxPublisher>();
        publisher.PublishAsync(default!, default).ThrowsAsyncForAnyArgs(new InvalidOperationException(new string('x', 5000)));

        await using var db2 = TestDbContext.Create(db.App);
        await new OutboxProcessor<TestDbContext>(db2, publisher, new FakeTimeProvider()).ProcessBatchAsync(10, Ct);

        var row = await db2.Set<OutboxMessage>().AsNoTracking().SingleAsync(Ct);
        row.ProcessedAt.ShouldBeNull();
        row.Attempts.ShouldBe(1);
        row.Error!.Length.ShouldBeLessThanOrEqualTo(2000);
    }

    [Fact]
    public async Task Poison_message_stops_after_max_attempts()
    {
        await using (var ctx = TestDbContext.Create(db.App)) { ctx.Orders.Add(NewOrder()); await ctx.SaveChangesAsync(Ct); }
        var publisher = Substitute.For<IOutboxPublisher>();
        publisher.PublishAsync(default!, default).ThrowsAsyncForAnyArgs(new InvalidOperationException("always"));

        for (var i = 0; i < OutboxProcessor.MaxAttempts + 3; i++)
        {
            await using var d = TestDbContext.Create(db.App);
            await new OutboxProcessor<TestDbContext>(d, publisher, new FakeTimeProvider()).ProcessBatchAsync(10, Ct);
        }

        await publisher.ReceivedWithAnyArgs(OutboxProcessor.MaxAttempts).PublishAsync(default!, default);
    }

    [Fact]
    public async Task Inbox_accepts_a_message_once_per_consumer()
    {
        await using var ctx = TestDbContext.Create(db.App);
        var guard = new InboxGuard<TestDbContext>(ctx);
        var id = Ids.New();

        (await guard.TryMarkProcessedAsync(id, "ordering.notify", Ct)).ShouldBeTrue();
        (await guard.TryMarkProcessedAsync(id, "ordering.notify", Ct)).ShouldBeFalse();
        (await guard.TryMarkProcessedAsync(id, "finance.ledger", Ct)).ShouldBeTrue();
    }
}

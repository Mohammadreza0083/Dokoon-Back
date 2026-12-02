using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class UnitOfWorkTests(PostgresFixture db) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await TestSchema.EnsureAsync(db.Owner, Ct);
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static TestOrder NewOrder(Guid id) => new(id, "uow", DateTimeOffset.UtcNow, new Point(51.4, 35.7) { SRID = 4326 });

    private async Task<bool> Exists(Guid id)
    {
        await using var context = TestDbContext.Create(db.App);
        return await context.Orders.AnyAsync(o => o.Id == id, Ct);
    }

    [Fact]
    public async Task Commit_saves_pending_changes_and_commits()
    {
        var id = Ids.New();
        await using var context = TestDbContext.Create(db.App);
        var unitOfWork = new EfUnitOfWork<TestDbContext>(context);

        await unitOfWork.BeginAsync(Ct);
        context.Orders.Add(NewOrder(id));
        await unitOfWork.CommitAsync(Ct);

        (await Exists(id)).ShouldBeTrue();
    }

    [Fact]
    public async Task Rollback_discards_saved_and_pending_changes()
    {
        var saved = Ids.New();
        await using var context = TestDbContext.Create(db.App);
        var unitOfWork = new EfUnitOfWork<TestDbContext>(context);

        await unitOfWork.BeginAsync(Ct);
        context.Orders.Add(NewOrder(saved));
        await context.SaveChangesAsync(Ct);
        context.Orders.Add(NewOrder(Ids.New()));
        await unitOfWork.RollbackAsync(Ct);

        (await Exists(saved)).ShouldBeFalse();
        context.ChangeTracker.Entries().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_unique_key_taken_by_another_request_is_a_concurrency_conflict_not_a_crash()
    {
        var id = Ids.New();
        await using (var first = TestDbContext.Create(db.App))
        {
            first.Orders.Add(NewOrder(id));
            await first.SaveChangesAsync(Ct);
        }

        await using var context = TestDbContext.Create(db.App);
        var unitOfWork = new EfUnitOfWork<TestDbContext>(context);
        await unitOfWork.BeginAsync(Ct);
        context.Orders.Add(NewOrder(id));

        await Should.ThrowAsync<Dokoon.BuildingBlocks.Application.ConcurrencyConflictException>(() => unitOfWork.CommitAsync(Ct));
        await unitOfWork.RollbackAsync(Ct);
    }
}

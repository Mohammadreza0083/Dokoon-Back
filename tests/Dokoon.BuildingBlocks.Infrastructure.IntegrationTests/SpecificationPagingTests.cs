using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Application.Specifications;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;

/// <summary>E3 T0: a specification translates to SQL, and keyset pages over Postgres never skip or repeat a row.</summary>
[Collection(nameof(PostgresCollection))]
public sealed class SpecificationPagingTests(PostgresFixture db) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly string _owner = "spec-" + Guid.NewGuid().ToString("N")[..8];

    private sealed class OrdersOf : Specification<TestOrder>
    {
        public OrdersOf(string customer, PageRequest page)
        {
            Where(o => o.CustomerName == customer);
            PageNewestFirst(o => o.PlacedAt, o => o.Id, page);
        }
    }

    public async ValueTask InitializeAsync()
    {
        await TestSchema.EnsureAsync(db.Owner, Ct);
        await using var ctx = TestDbContext.Create(db.App);
        var start = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < 9; i++)
        {
            // Three rows share each timestamp: the id must break the ties.
            ctx.Orders.Add(new TestOrder(Ids.New(), _owner, start.AddMinutes(i / 3), new Point(51.4, 35.7) { SRID = 4326 }));
        }

        ctx.Orders.Add(new TestOrder(Ids.New(), "someone-else", start, new Point(51.4, 35.7) { SRID = 4326 }));
        await ctx.SaveChangesAsync(Ct);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Pages_cover_every_row_once_in_newest_first_order()
    {
        await using var ctx = TestDbContext.Create(db.App);
        var seen = new List<TestOrder>();
        string? cursor = null;

        for (var guard = 0; guard < 10; guard++)
        {
            var read = await ctx.Orders.AsNoTracking().Apply(new OrdersOf(_owner, new PageRequest(cursor, 4))).ToListAsync(Ct);
            var page = CursorPaging.ToPage(read, 4, o => new CursorPosition(o.PlacedAt, o.Id), o => o);
            seen.AddRange(page.Items);
            cursor = page.NextCursor;
            if (cursor is null) break;
        }

        seen.Count.ShouldBe(9);
        seen.Select(o => o.Id).Distinct().Count().ShouldBe(9);
        seen.ShouldBe(seen.OrderByDescending(o => o.PlacedAt).ThenByDescending(o => o.Id).ToList());
    }

    [Fact]
    public async Task A_row_inserted_after_the_first_page_does_not_shift_later_pages()
    {
        await using var ctx = TestDbContext.Create(db.App);
        var first = await ctx.Orders.AsNoTracking().Apply(new OrdersOf(_owner, new PageRequest(null, 3))).ToListAsync(Ct);
        var page1 = CursorPaging.ToPage(first, 3, o => new CursorPosition(o.PlacedAt, o.Id), o => o.Id);

        ctx.Orders.Add(new TestOrder(Ids.New(), _owner, DateTimeOffset.UtcNow, new Point(51.4, 35.7) { SRID = 4326 }));
        await ctx.SaveChangesAsync(Ct);

        var second = await ctx.Orders.AsNoTracking().Apply(new OrdersOf(_owner, new PageRequest(page1.NextCursor, 3))).ToListAsync(Ct);
        second.Select(o => o.Id).Intersect(page1.Items).ShouldBeEmpty();
        second.Count.ShouldBe(4);
    }
}

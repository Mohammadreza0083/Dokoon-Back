using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Application.Specifications;

namespace Dokoon.BuildingBlocks.Application.Tests;

/// <summary>E3 T0: the Specification pattern and keyset paging, evaluated in memory.</summary>
public sealed class SpecificationTests
{
    public sealed record Row(Guid Id, string Owner, int Score, DateTimeOffset CreatedAt);

    private sealed class OwnedBy : Specification<Row>
    {
        public OwnedBy(string owner, int? minScore = null)
        {
            Where(r => r.Owner == owner);
            if (minScore is not null) Where(r => r.Score >= minScore);
        }
    }

    private sealed class Ordered : Specification<Row>
    {
        public Ordered(int? take = null)
        {
            OrderBy(r => r.Score);
            OrderByDescending(r => r.Owner);
            if (take is not null) Limit(take.Value);
        }
    }

    private sealed class Everything : Specification<Row>;

    private sealed class Newest : Specification<Row>
    {
        public Newest(string owner, PageRequest page)
        {
            Where(r => r.Owner == owner);
            PageNewestFirst(r => r.CreatedAt, r => r.Id, page);
        }
    }

    private sealed class BadLimit : Specification<Row>
    {
        public BadLimit(int n) => Limit(n);
    }

    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    private static Row R(string owner, int score, int minutes, Guid? id = null)
        => new(id ?? Guid.CreateVersion7(), owner, score, T0.AddMinutes(minutes));

    [Fact]
    public void Where_calls_are_joined_with_and()
    {
        var rows = new[] { R("a", 1, 0), R("a", 5, 1), R("b", 9, 2) };

        var result = rows.AsQueryable().Apply(new OwnedBy("a", minScore: 3)).ToList();

        result.ShouldHaveSingleItem().Score.ShouldBe(5);
    }

    [Fact]
    public void Is_satisfied_by_uses_the_same_criteria()
    {
        var spec = new OwnedBy("a", minScore: 3);

        spec.IsSatisfiedBy(R("a", 3, 0)).ShouldBeTrue();
        spec.IsSatisfiedBy(R("a", 2, 0)).ShouldBeFalse();
        spec.IsSatisfiedBy(R("b", 9, 0)).ShouldBeFalse();
    }

    [Fact]
    public void A_specification_without_criteria_matches_everything()
    {
        var spec = new Everything();

        spec.Criteria.ShouldBeNull();
        spec.IsSatisfiedBy(R("x", 0, 0)).ShouldBeTrue();
        new[] { R("a", 1, 0), R("b", 2, 0) }.AsQueryable().Apply(spec).Count().ShouldBe(2);
    }

    [Fact]
    public void Later_orderings_break_ties_of_earlier_ones()
    {
        var rows = new[] { R("a", 2, 0), R("c", 1, 0), R("b", 1, 0) };

        var result = rows.AsQueryable().Apply(new Ordered()).Select(r => r.Owner).ToList();

        result.ShouldBe(["c", "b", "a"]);
        new Ordered().Ordering.Count.ShouldBe(2);
        new Ordered().Ordering[1].Descending.ShouldBeTrue();
    }

    [Fact]
    public void Limit_caps_the_rows_after_ordering()
    {
        var rows = new[] { R("a", 3, 0), R("b", 1, 0), R("c", 2, 0) };

        rows.AsQueryable().Apply(new Ordered(take: 2)).Select(r => r.Score).ToList().ShouldBe([1, 2]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Limit_below_one_is_refused(int n)
        => Should.Throw<ArgumentOutOfRangeException>(() => new BadLimit(n));

    [Fact]
    public void First_page_is_newest_first_and_reads_one_extra_row()
    {
        var rows = Enumerable.Range(0, 5).Select(i => R("a", 0, i)).Append(R("b", 0, 99)).ToArray();

        var spec = new Newest("a", new PageRequest(null, 2));
        var read = rows.AsQueryable().Apply(spec).ToList();

        spec.Take.ShouldBe(3);
        read.Select(r => r.CreatedAt).ShouldBe([T0.AddMinutes(4), T0.AddMinutes(3), T0.AddMinutes(2)]);
    }

    [Fact]
    public void After_a_cursor_only_strictly_older_rows_come_and_ties_are_ordered_by_id()
    {
        var low = new Guid("00000000-0000-7000-8000-000000000001");
        var mid = new Guid("00000000-0000-7000-8000-000000000002");
        var high = new Guid("00000000-0000-7000-8000-000000000003");
        var rows = new[] { R("a", 0, 5, low), R("a", 0, 5, mid), R("a", 0, 5, high), R("a", 0, 1) };

        var cursor = CursorCodec.Encode(new CursorPosition(T0.AddMinutes(5), mid));
        var read = rows.AsQueryable().Apply(new Newest("a", new PageRequest(cursor, 10))).ToList();

        read.Select(r => r.Id).Take(1).ShouldBe([low]);
        read.Count.ShouldBe(2);
    }

    [Fact]
    public void An_undecodable_cursor_is_an_argument_error()
        => Should.Throw<ArgumentException>(() => new Newest("a", new PageRequest("not-a-cursor", 10)));

    [Fact]
    public void To_page_gives_a_cursor_only_when_more_rows_exist()
    {
        var rows = new[] { R("a", 0, 3), R("a", 0, 2), R("a", 0, 1) };

        var full = CursorPaging.ToPage(rows, 2, r => new CursorPosition(r.CreatedAt, r.Id), r => r.Id);
        var last = CursorPaging.ToPage(rows[..2], 2, r => new CursorPosition(r.CreatedAt, r.Id), r => r.Id);

        full.Items.ShouldBe([rows[0].Id, rows[1].Id]);
        CursorCodec.TryDecode(full.NextCursor, out var pos).ShouldBeTrue();
        pos.ShouldBe(new CursorPosition(rows[1].CreatedAt, rows[1].Id));
        last.Items.Count.ShouldBe(2);
        last.NextCursor.ShouldBeNull();
    }

    [Fact]
    public void Walking_every_page_returns_every_row_exactly_once_even_with_equal_sort_keys()
    {
        var rows = Enumerable.Range(0, 11).Select(i => R("a", 0, i / 3)).ToArray();
        var seen = new List<Guid>();
        string? cursor = null;

        for (var guard = 0; guard < 20; guard++)
        {
            var read = rows.AsQueryable().Apply(new Newest("a", new PageRequest(cursor, 4))).ToList();
            var page = CursorPaging.ToPage(read, 4, r => new CursorPosition(r.CreatedAt, r.Id), r => r.Id);
            seen.AddRange(page.Items);
            cursor = page.NextCursor;
            if (cursor is null) break;
        }

        seen.Count.ShouldBe(11);
        seen.Distinct().Count().ShouldBe(11);
    }
}

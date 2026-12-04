using System.Linq.Expressions;
using Dokoon.BuildingBlocks.Application.Paging;

namespace Dokoon.BuildingBlocks.Application.Specifications;

/// <summary>One ordering step. The first clause orders, every later one breaks ties (ThenBy).</summary>
public sealed record OrderClause(LambdaExpression KeySelector, bool Descending);

/// <summary>
/// A named, reusable query rule (filter, ordering, size). Repositories and read stores apply a
/// specification instead of writing LINQ inline, so every rule (ownership, soft delete, paging) lives
/// in one testable place. Pure LINQ: no EF Core dependency, so it is evaluated the same in memory and in SQL.
/// </summary>
public abstract class Specification<T>
{
    private readonly List<OrderClause> _ordering = [];

    /// <summary>All Where calls joined with AND; null means "every row".</summary>
    public Expression<Func<T, bool>>? Criteria { get; private set; }

    public IReadOnlyList<OrderClause> Ordering => _ordering;

    /// <summary>Maximum rows to read; null means no limit.</summary>
    public int? Take { get; private set; }

    /// <summary>Adds a condition; several calls are combined with AND.</summary>
    protected void Where(Expression<Func<T, bool>> predicate) => throw new NotImplementedException();

    protected void OrderBy<TKey>(Expression<Func<T, TKey>> key) => throw new NotImplementedException();

    protected void OrderByDescending<TKey>(Expression<Func<T, TKey>> key) => throw new NotImplementedException();

    /// <param name="count">At least 1.</param>
    protected void Limit(int count) => throw new NotImplementedException();

    /// <summary>
    /// Keyset paging, newest first, on (<paramref name="sortKey"/> desc, <paramref name="id"/> desc).
    /// After a cursor only strictly older rows qualify; equal sort keys are ordered by id. Reads
    /// <c>page.Limit + 1</c> rows so <see cref="CursorPaging.ToPage{T, TOut}"/> knows whether a next page exists.
    /// </summary>
    /// <exception cref="ArgumentException">The cursor cannot be decoded (the validator should have refused it).</exception>
    protected void PageNewestFirst(Expression<Func<T, DateTimeOffset>> sortKey, Expression<Func<T, Guid>> id, PageRequest page)
        => throw new NotImplementedException();

    /// <summary>Evaluates the criteria in memory (domain checks, tests).</summary>
    public bool IsSatisfiedBy(T candidate) => throw new NotImplementedException();
}

public static class SpecificationEvaluator
{
    /// <summary>Applies criteria, then ordering, then Take.</summary>
    public static IQueryable<T> Apply<T>(this IQueryable<T> source, Specification<T> specification)
        => throw new NotImplementedException();
}

public static class CursorPaging
{
    /// <summary>
    /// Turns rows read by a <c>PageNewestFirst</c> specification (up to limit + 1) into a page: at most
    /// <paramref name="limit"/> items, and a cursor at the last returned item only when more rows exist.
    /// </summary>
    public static CursorPage<TOut> ToPage<T, TOut>(
        IReadOnlyList<T> rows, int limit, Func<T, CursorPosition> position, Func<T, TOut> map)
        => throw new NotImplementedException();
}

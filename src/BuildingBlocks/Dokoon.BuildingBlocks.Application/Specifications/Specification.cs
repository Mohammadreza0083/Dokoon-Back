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
    protected void Where(Expression<Func<T, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        if (Criteria is null)
        {
            Criteria = predicate;
            return;
        }

        var parameter = Criteria.Parameters[0];
        var right = new ReplaceParameter(predicate.Parameters[0], parameter).Visit(predicate.Body);
        Criteria = Expression.Lambda<Func<T, bool>>(Expression.AndAlso(Criteria.Body, right), parameter);
    }

    private sealed class ReplaceParameter(ParameterExpression parameter, Expression replacement) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node)
            => node == parameter ? replacement : node;
    }

    protected void OrderBy<TKey>(Expression<Func<T, TKey>> key) => AddOrdering(key, descending: false);

    protected void OrderByDescending<TKey>(Expression<Func<T, TKey>> key) => AddOrdering(key, descending: true);

    private void AddOrdering(LambdaExpression key, bool descending)
    {
        ArgumentNullException.ThrowIfNull(key);
        _ordering.Add(new OrderClause(key, descending));
    }

    /// <param name="count">At least 1.</param>
    protected void Limit(int count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        Take = count;
    }

    /// <summary>
    /// Keyset paging, newest first, on (<paramref name="sortKey"/> desc, <paramref name="id"/> desc).
    /// After a cursor only strictly older rows qualify; equal sort keys are ordered by id. Reads
    /// <c>page.Limit + 1</c> rows so <see cref="CursorPaging.ToPage{T, TOut}"/> knows whether a next page exists.
    /// </summary>
    /// <exception cref="ArgumentException">The cursor cannot be decoded (the validator should have refused it).</exception>
    protected void PageNewestFirst(Expression<Func<T, DateTimeOffset>> sortKey, Expression<Func<T, Guid>> id, PageRequest page)
    {
        ArgumentNullException.ThrowIfNull(sortKey);
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentOutOfRangeException.ThrowIfLessThan(page.Limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(page.Limit, PageRequestValidator.MaxLimit);

        if (page.Cursor is not null)
        {
            if (!CursorCodec.TryDecode(page.Cursor, out var cursor))
            {
                throw new ArgumentException("The cursor is not valid.", nameof(page));
            }

            var parameter = sortKey.Parameters[0];
            var idBody = new ReplaceParameter(id.Parameters[0], parameter).Visit(id.Body);
            Expression<Func<DateTimeOffset, Guid, bool>> after = (time, key) =>
                time < cursor.SortKey || (time == cursor.SortKey && key.CompareTo(cursor.Id) < 0);
            var body = new ReplaceParameter(after.Parameters[0], sortKey.Body).Visit(after.Body);
            body = new ReplaceParameter(after.Parameters[1], idBody).Visit(body);
            Where(Expression.Lambda<Func<T, bool>>(body, parameter));
        }

        OrderByDescending(sortKey);
        OrderByDescending(id);
        Limit(page.Limit + 1);
    }

    /// <summary>Evaluates the criteria in memory (domain checks, tests).</summary>
    public bool IsSatisfiedBy(T candidate) => Criteria?.Compile()(candidate) ?? true;
}

public static class SpecificationEvaluator
{
    /// <summary>Applies criteria, then ordering, then Take.</summary>
    public static IQueryable<T> Apply<T>(this IQueryable<T> source, Specification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);
        if (specification.Criteria is { } criteria)
        {
            source = source.Where(criteria);
        }

        for (var i = 0; i < specification.Ordering.Count; i++)
        {
            var clause = specification.Ordering[i];
            var method = (i == 0, clause.Descending) switch
            {
                (true, false) => nameof(Queryable.OrderBy),
                (true, true) => nameof(Queryable.OrderByDescending),
                (false, false) => nameof(Queryable.ThenBy),
                _ => nameof(Queryable.ThenByDescending),
            };
            var expression = Expression.Call(typeof(Queryable), method, [typeof(T), clause.KeySelector.ReturnType],
                source.Expression, Expression.Quote(clause.KeySelector));
            source = source.Provider.CreateQuery<T>(expression);
        }

        return specification.Take is { } count ? source.Take(count) : source;
    }
}

public static class CursorPaging
{
    /// <summary>
    /// Turns rows read by a <c>PageNewestFirst</c> specification (up to limit + 1) into a page: at most
    /// <paramref name="limit"/> items, and a cursor at the last returned item only when more rows exist.
    /// </summary>
    public static CursorPage<TOut> ToPage<T, TOut>(
        IReadOnlyList<T> rows, int limit, Func<T, CursorPosition> position, Func<T, TOut> map)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(position);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);

        var items = rows.Take(limit).Select(map).ToArray();
        var nextCursor = rows.Count > limit ? CursorCodec.Encode(position(rows[limit - 1])) : null;
        return new CursorPage<TOut>(items, nextCursor);
    }
}

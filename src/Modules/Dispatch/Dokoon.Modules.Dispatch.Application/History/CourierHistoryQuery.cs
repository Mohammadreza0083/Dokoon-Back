using System.Globalization;
using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.History;

public sealed record CourierHistoryQuery(Guid CourierUserId, string? Cursor) : IQuery<Result<CourierHistoryPage>>;

public sealed class CourierHistoryQueryValidator : AbstractValidator<CourierHistoryQuery>
{
    public CourierHistoryQueryValidator()
    {
        RuleFor(query => query.CourierUserId).NotEmpty();
        RuleFor(query => query.Cursor).Must(cursor => CursorCodec.TryDecode(cursor, out _))
            .When(query => query.Cursor is not null)
            .WithMessage("The cursor is not valid.");
    }
}

/// <summary>One finished job of the courier, already reduced to what history may show.</summary>
public sealed record CourierHistoryRow(Guid Id, Guid OrderId, string Status, long Earn, bool Cash,
    long? CashCollected, DateTimeOffset At);

public interface ICourierHistoryStore
{
    Task<IReadOnlyList<CourierHistoryRow>> ListAsync(Guid courierUserId, CursorPosition? after, int take,
        CancellationToken ct);
}

/// <summary>
/// The courier's own finished deliveries, newest first. No customer phone, name or full address:
/// the row carries the order id only and the dispatch line snapshot supplies the area.
/// </summary>
public sealed class CourierHistoryQueryHandler(ICourierHistoryStore history, IOrderDispatchInfo orders)
    : IQueryHandler<CourierHistoryQuery, Result<CourierHistoryPage>>
{
    public const int PageSize = 20;

    public async ValueTask<Result<CourierHistoryPage>> Handle(CourierHistoryQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var after = CursorCodec.TryDecode(request.Cursor, out var position) ? position : (CursorPosition?)null;
        var rows = await history.ListAsync(request.CourierUserId, after, PageSize + 1, cancellationToken);
        var page = rows.Take(PageSize).ToArray();
        var next = rows.Count > PageSize && page.Length > 0
            ? CursorCodec.Encode(new CursorPosition(page[^1].At, page[^1].Id))
            : null;

        var items = new List<CourierHistoryItem>(page.Length);
        foreach (var row in page)
        {
            var order = await orders.GetAsync(row.OrderId, cancellationToken);
            if (order is null)
            {
                continue;
            }

            items.Add(new CourierHistoryItem(row.Id, int.Parse(order.Number, CultureInfo.InvariantCulture),
                order.RestaurantName, order.CustomerArea, row.Earn, row.Cash, row.CashCollected, row.Status, row.At));
        }

        return new CourierHistoryPage(items, next);
    }
}

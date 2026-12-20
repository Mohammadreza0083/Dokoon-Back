using System.Text.Json.Serialization;
using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Notifications.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;
using Riok.Mapperly.Abstractions;

namespace Dokoon.Modules.Notifications.Application.Inbox;

public sealed record NotificationDto(Guid Id, string Title, string Body, bool Read, DateTimeOffset CreatedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] NotificationTargetDto? Target);
public sealed record NotificationTargetDto(string Screen, Guid? Id);
public sealed record NotificationPageDto(IReadOnlyList<NotificationDto> Items, string? NextCursor);
public sealed record RestaurantNotificationDto(Guid Id, string Title, string Text, DateTimeOffset CreatedAt, bool Unread);

public sealed record ListNotificationsQuery(Guid UserId, string? Cursor) : IQuery<Result<NotificationPageDto>>;

public sealed class ListNotificationsQueryValidator : AbstractValidator<ListNotificationsQuery>
{
    public ListNotificationsQueryValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Cursor).Must(cursor => cursor is null || CursorCodec.TryDecode(cursor, out _))
            .WithMessage("The cursor is not valid.");
    }
}

public sealed class ListNotificationsQueryHandler(INotificationInbox inbox) : IQueryHandler<ListNotificationsQuery, Result<NotificationPageDto>>
{
    private const int PageSize = 20;

    public async ValueTask<Result<NotificationPageDto>> Handle(ListNotificationsQuery request, CancellationToken cancellationToken)
    {
        CursorPosition? cursor = CursorCodec.TryDecode(request.Cursor, out var position) ? position : null;
        var rows = await inbox.ListAsync(NotificationAudience.Customer, request.UserId, cursor, PageSize + 1, cancellationToken);
        var items = rows.Take(PageSize).Select(NotificationMapper.ToCustomer).ToArray();
        var next = rows.Count > PageSize ? CursorCodec.Encode(new(items[^1].CreatedAt, items[^1].Id)) : null;
        return new NotificationPageDto(items, next);
    }
}

public sealed record MarkNotificationsReadCommand(Guid UserId, IReadOnlyList<Guid>? Ids, bool All) : ICommand<Result>;

public sealed class MarkNotificationsReadCommandValidator : AbstractValidator<MarkNotificationsReadCommand>
{
    public MarkNotificationsReadCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Ids).Must(ids => ids is null or { Count: <= 100 }).WithMessage("At most 100 ids may be supplied.");
        RuleFor(x => x.Ids).NotEmpty().When(x => !x.All).WithMessage("Supply ids or set all to true.");
    }
}

public sealed class MarkNotificationsReadCommandHandler(INotificationInbox inbox, TimeProvider clock)
    : ICommandHandler<MarkNotificationsReadCommand, Result>
{
    public async ValueTask<Result> Handle(MarkNotificationsReadCommand request, CancellationToken cancellationToken)
    {
        await inbox.MarkReadAsync(NotificationAudience.Customer, request.UserId, request.All ? null : request.Ids ?? [],
            clock.GetUtcNow(), cancellationToken);
        return Result.Success();
    }
}

public sealed record ListRestaurantNotificationsQuery(Guid ManagerUserId) : IQuery<Result<IReadOnlyList<RestaurantNotificationDto>>>;

public sealed class ListRestaurantNotificationsQueryValidator : AbstractValidator<ListRestaurantNotificationsQuery>
{
    public ListRestaurantNotificationsQueryValidator() => RuleFor(x => x.ManagerUserId).NotEmpty();
}

public sealed class ListRestaurantNotificationsQueryHandler(INotificationInbox inbox, IRestaurantCatalog catalog)
    : IQueryHandler<ListRestaurantNotificationsQuery, Result<IReadOnlyList<RestaurantNotificationDto>>>
{
    public async ValueTask<Result<IReadOnlyList<RestaurantNotificationDto>>> Handle(ListRestaurantNotificationsQuery request,
        CancellationToken cancellationToken)
    {
        if (await catalog.RestaurantOfManagerAsync(request.ManagerUserId, cancellationToken) is not { } restaurantId)
        {
            return CommonErrors.Forbidden;
        }

        var rows = await inbox.ListAsync(NotificationAudience.Restaurant, restaurantId, null, 50, cancellationToken);
        return Result<IReadOnlyList<RestaurantNotificationDto>>.Success(rows.Select(NotificationMapper.ToRestaurant).ToArray());
    }
}

public sealed record MarkRestaurantNotificationsReadCommand(Guid ManagerUserId, IReadOnlyList<Guid>? Ids, bool IdsSpecified)
    : ICommand<Result>;

public sealed class MarkRestaurantNotificationsReadCommandValidator : AbstractValidator<MarkRestaurantNotificationsReadCommand>
{
    public MarkRestaurantNotificationsReadCommandValidator()
    {
        RuleFor(x => x.ManagerUserId).NotEmpty();
        RuleFor(x => x.Ids).NotNull().When(x => x.IdsSpecified).WithMessage("Omit ids to mark all notifications as read.");
        RuleFor(x => x.Ids).Must(ids => ids is null or { Count: <= 100 }).WithMessage("At most 100 ids may be supplied.");
    }
}

public sealed class MarkRestaurantNotificationsReadCommandHandler(INotificationInbox inbox, IRestaurantCatalog catalog, TimeProvider clock)
    : ICommandHandler<MarkRestaurantNotificationsReadCommand, Result>
{
    public async ValueTask<Result> Handle(MarkRestaurantNotificationsReadCommand request, CancellationToken cancellationToken)
    {
        if (await catalog.RestaurantOfManagerAsync(request.ManagerUserId, cancellationToken) is not { } restaurantId)
        {
            return CommonErrors.Forbidden;
        }

        await inbox.MarkReadAsync(NotificationAudience.Restaurant, restaurantId, request.Ids, clock.GetUtcNow(), cancellationToken);
        return Result.Success();
    }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class NotificationMapper
{
    public static NotificationDto ToCustomer(Notification row) => ToCustomer(row, row.ReadAt is not null,
        row.TargetScreen is { } screen ? new NotificationTargetDto(screen, row.TargetId) : null);

    public static RestaurantNotificationDto ToRestaurant(Notification row) => ToRestaurant(row, row.ReadAt is null);

    private static partial NotificationDto ToCustomer(Notification row, bool read, NotificationTargetDto? target);

    [MapProperty(nameof(Notification.Body), nameof(RestaurantNotificationDto.Text))]
    private static partial RestaurantNotificationDto ToRestaurant(Notification row, bool unread);
}

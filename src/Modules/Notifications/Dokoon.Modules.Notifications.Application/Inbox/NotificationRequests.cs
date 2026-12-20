// TDD skeleton (E9)
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Notifications.Application.Inbox;

public sealed record NotificationDto(Guid Id, string Title, string Body, bool Read, DateTimeOffset CreatedAt, NotificationTargetDto? Target);
public sealed record NotificationTargetDto(string Screen, Guid? Id);
public sealed record NotificationPageDto(IReadOnlyList<NotificationDto> Items, string? NextCursor);
public sealed record RestaurantNotificationDto(Guid Id, string Title, string Text, DateTimeOffset CreatedAt, bool Unread);

public sealed record ListNotificationsQuery(Guid UserId, string? Cursor) : IQuery<Result<NotificationPageDto>>;

public sealed class ListNotificationsQueryValidator : AbstractValidator<ListNotificationsQuery>;

public sealed class ListNotificationsQueryHandler : IQueryHandler<ListNotificationsQuery, Result<NotificationPageDto>>
{
    public ValueTask<Result<NotificationPageDto>> Handle(ListNotificationsQuery request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

public sealed record MarkNotificationsReadCommand(Guid UserId, IReadOnlyList<Guid>? Ids, bool All) : ICommand<Result>;

public sealed class MarkNotificationsReadCommandValidator : AbstractValidator<MarkNotificationsReadCommand>;

public sealed class MarkNotificationsReadCommandHandler : ICommandHandler<MarkNotificationsReadCommand, Result>
{
    public ValueTask<Result> Handle(MarkNotificationsReadCommand request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

public sealed record ListRestaurantNotificationsQuery(Guid RestaurantId) : IQuery<Result<IReadOnlyList<RestaurantNotificationDto>>>;

public sealed class ListRestaurantNotificationsQueryValidator : AbstractValidator<ListRestaurantNotificationsQuery>;

public sealed class ListRestaurantNotificationsQueryHandler : IQueryHandler<ListRestaurantNotificationsQuery, Result<IReadOnlyList<RestaurantNotificationDto>>>
{
    public ValueTask<Result<IReadOnlyList<RestaurantNotificationDto>>> Handle(ListRestaurantNotificationsQuery request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

public sealed record MarkRestaurantNotificationsReadCommand(Guid RestaurantId, IReadOnlyList<Guid>? Ids) : ICommand<Result>;

public sealed class MarkRestaurantNotificationsReadCommandValidator : AbstractValidator<MarkRestaurantNotificationsReadCommand>;

public sealed class MarkRestaurantNotificationsReadCommandHandler : ICommandHandler<MarkRestaurantNotificationsReadCommand, Result>
{
    public ValueTask<Result> Handle(MarkRestaurantNotificationsReadCommand request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

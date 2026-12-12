using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Ordering.Domain;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.CustomerOrders;

public sealed record CustomerOrderForChanges(Guid Id, Guid RestaurantId, OrderStatus Status, Guid? CourierId,
    DateTimeOffset? RatedAt, int ReportCount);
public sealed record CustomerOrderChange(Guid Id, OrderStatus Status, int Step);
public sealed record OrderRating(Guid OrderId, Guid UserId, int RestaurantStars, int? CourierStars, string? Text, DateTimeOffset At);
public sealed record OrderReport(Guid OrderId, Guid UserId, string TypeId, string Text,
    IReadOnlyList<Guid> PhotoUploadIds, DateTimeOffset At);

public interface ICustomerOrderStore
{
    Task<CustomerOrderForChanges?> GetOwnedAsync(Guid orderId, Guid userId, CancellationToken ct);

    Task<Result<CustomerOrderChange>> CancelAsync(Guid orderId, Guid userId, string reasonId, string? text,
        DateTimeOffset at, CancellationToken ct);

    Task<Guid> AddRatingAsync(OrderRating rating, CancellationToken ct);

    Task<Guid> AddReportAsync(OrderReport report, CancellationToken ct);

    /// <summary>One page of the customer's orders, newest first, plus one extra row to know whether more exist.</summary>
    Task<IReadOnlyList<Order>> ListAsync(Guid userId, bool active, BuildingBlocks.Application.Paging.CursorPosition? after,
        int take, CancellationToken ct);

    /// <summary>The aggregate when the order belongs to the customer; null otherwise (never another customer's).</summary>
    Task<Order?> FindOwnedAsync(Guid orderId, Guid userId, CancellationToken ct);
}

public sealed record CancelOrderCommand(Guid OrderId, Guid UserId, string ReasonId, string? Text = null)
    : ICommand<Result<CustomerOrderChange>>;
public sealed record RateOrderCommand(Guid OrderId, Guid UserId, int RestaurantStars, int? CourierStars = null, string? Text = null)
    : ICommand<Result<Guid>>;
public sealed record ReportOrderCommand(Guid OrderId, Guid UserId, string TypeId, string Text, IReadOnlyList<Guid> PhotoUploadIds)
    : ICommand<Result<Guid>>;

public static class CustomerOrderReasons
{
    public static readonly IReadOnlySet<string> Cancel = new HashSet<string> { "mistake", "too_slow", "change", "other" };
    public static readonly IReadOnlySet<string> Report = new HashSet<string> { "missing", "wrong", "late", "quality", "other" };
    public const int MaxReportsPerOrder = 3;
}

public sealed class CancelOrderCommandValidator : AbstractValidator<CancelOrderCommand>
{
    public CancelOrderCommandValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.UserId).NotEmpty();
        RuleFor(command => command.ReasonId).Must(reason => CustomerOrderReasons.Cancel.Contains(reason));
        RuleFor(command => command.Text).MaximumLength(300);
    }
}

public sealed class RateOrderCommandValidator : AbstractValidator<RateOrderCommand>
{
    public RateOrderCommandValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.UserId).NotEmpty();
        RuleFor(command => command.RestaurantStars).InclusiveBetween(1, 5);
        RuleFor(command => command.CourierStars).InclusiveBetween(1, 5).When(command => command.CourierStars is not null);
        RuleFor(command => command.Text).MaximumLength(500);
    }
}

public sealed class ReportOrderCommandValidator : AbstractValidator<ReportOrderCommand>
{
    public ReportOrderCommandValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.UserId).NotEmpty();
        RuleFor(command => command.TypeId).Must(type => CustomerOrderReasons.Report.Contains(type));
        RuleFor(command => command.Text).Length(3, 500);
        RuleFor(command => command.PhotoUploadIds).Must(ids => ids is { Count: <= 3 })
            .WithMessage("At most three photos are allowed.");
        RuleFor(command => command.PhotoUploadIds).Must(ids => ids is null || ids.Distinct().Count() == ids.Count)
            .WithMessage("A photo is attached twice.");
    }
}

public sealed class CancelOrderHandler(ICustomerOrderStore orders, TimeProvider clock)
    : ICommandHandler<CancelOrderCommand, Result<CustomerOrderChange>>
{
    public async ValueTask<Result<CustomerOrderChange>> Handle(CancelOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var owned = await orders.GetOwnedAsync(command.OrderId, command.UserId, cancellationToken);
        if (owned is null)
        {
            return CommonErrors.NotFound;
        }

        if (owned.Status != OrderStatus.Placed)
        {
            return OrderingErrors.CancelNotAllowed;
        }

        return await orders.CancelAsync(command.OrderId, command.UserId, command.ReasonId, command.Text,
            clock.GetUtcNow(), cancellationToken);
    }
}

public sealed class RateOrderHandler(ICustomerOrderStore orders, TimeProvider clock)
    : ICommandHandler<RateOrderCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(RateOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var owned = await orders.GetOwnedAsync(command.OrderId, command.UserId, cancellationToken);
        if (owned is null)
        {
            return CommonErrors.NotFound;
        }

        if (owned.Status != OrderStatus.Delivered)
        {
            return OrderingErrors.OrderNotDelivered;
        }

        if (owned.RatedAt is not null)
        {
            return OrderingErrors.AlreadyRated;
        }

        // No courier in E6, so courier stars are dropped instead of stored against nobody.
        var courierStars = owned.CourierId is null ? null : command.CourierStars;
        return await orders.AddRatingAsync(new OrderRating(command.OrderId, command.UserId, command.RestaurantStars,
            courierStars, command.Text, clock.GetUtcNow()), cancellationToken);
    }
}

public sealed class ReportOrderHandler(ICustomerOrderStore orders, IUploadQuery uploads, TimeProvider clock)
    : ICommandHandler<ReportOrderCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(ReportOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var owned = await orders.GetOwnedAsync(command.OrderId, command.UserId, cancellationToken);
        if (owned is null)
        {
            return CommonErrors.NotFound;
        }

        if (owned.Status is OrderStatus.PendingPayment)
        {
            return OrderingErrors.OrderStateConflict;
        }

        if (owned.ReportCount >= CustomerOrderReasons.MaxReportsPerOrder)
        {
            return OrderingErrors.ReportLimit;
        }

        foreach (var photo in command.PhotoUploadIds ?? [])
        {
            if (await uploads.GetOwnedAsync(photo, command.UserId, cancellationToken) is null)
            {
                return OrderingErrors.UploadNotFound;
            }
        }

        return await orders.AddReportAsync(new OrderReport(command.OrderId, command.UserId, command.TypeId, command.Text,
            command.PhotoUploadIds ?? [], clock.GetUtcNow()), cancellationToken);
    }
}

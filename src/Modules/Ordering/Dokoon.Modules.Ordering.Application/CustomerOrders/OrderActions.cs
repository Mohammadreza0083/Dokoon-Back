// TDD skeleton (E6)
using Dokoon.Modules.Media.Contracts;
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
}

public sealed record CancelOrderCommand(Guid OrderId, Guid UserId, string ReasonId, string? Text = null)
    : ICommand<Result<CustomerOrderChange>>;
public sealed record RateOrderCommand(Guid OrderId, Guid UserId, int RestaurantStars, int? CourierStars = null, string? Text = null)
    : ICommand<Result<Guid>>;
public sealed record ReportOrderCommand(Guid OrderId, Guid UserId, string TypeId, string Text, IReadOnlyList<Guid> PhotoUploadIds)
    : ICommand<Result<Guid>>;

public sealed class CancelOrderCommandValidator : AbstractValidator<CancelOrderCommand>;
public sealed class RateOrderCommandValidator : AbstractValidator<RateOrderCommand>;
public sealed class ReportOrderCommandValidator : AbstractValidator<ReportOrderCommand>;

public sealed class CancelOrderHandler(ICustomerOrderStore orders, TimeProvider clock)
    : ICommandHandler<CancelOrderCommand, Result<CustomerOrderChange>>
{
    public ValueTask<Result<CustomerOrderChange>> Handle(CancelOrderCommand command, CancellationToken cancellationToken)
    {
        _ = (orders, clock);
        throw new NotImplementedException();
    }
}

public sealed class RateOrderHandler(ICustomerOrderStore orders, TimeProvider clock)
    : ICommandHandler<RateOrderCommand, Result<Guid>>
{
    public ValueTask<Result<Guid>> Handle(RateOrderCommand command, CancellationToken cancellationToken)
    {
        _ = (orders, clock);
        throw new NotImplementedException();
    }
}

public sealed class ReportOrderHandler(ICustomerOrderStore orders, IUploadQuery uploads, TimeProvider clock)
    : ICommandHandler<ReportOrderCommand, Result<Guid>>
{
    public ValueTask<Result<Guid>> Handle(ReportOrderCommand command, CancellationToken cancellationToken)
    {
        _ = (orders, uploads, clock);
        throw new NotImplementedException();
    }
}

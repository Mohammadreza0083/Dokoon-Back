using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Content.Contracts;
using Dokoon.Modules.Ordering.Domain;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.RestaurantOrders;

public sealed record CourierRescueQuoteDto(string QuoteId, long CustomerPaidFee, long LoghmechiFee, long Difference,
    string TermsVersion, DateTimeOffset ExpiresAt);

public sealed record CourierRescueQuote(Guid OrderId, Guid RestaurantId, CourierRescueQuoteDto View);

public interface ICourierRescueQuoteStore
{
    Task<Result> IssueAsync(CourierRescueQuote quote, CancellationToken ct);
    Task<CourierRescueQuote?> FindAsync(Guid restaurantId, Guid quoteId, CancellationToken ct);
}

public interface ICourierRescueOrderStore
{
    Task<Order?> LockOwnedAsync(Guid orderId, Guid restaurantId, CancellationToken ct);
}

public sealed record QuoteLoghmechiCourierQuery(Guid OrderId, Guid ManagerId) : IQuery<Result<CourierRescueQuoteDto>>;

public sealed record RequestLoghmechiCourierCommand(Guid OrderId, Guid ManagerId, string? QuoteId, bool Acknowledged)
    : ICommand<Result<RestaurantOrderDto>>;

public sealed record ShipOwnCourierCommand(Guid OrderId, Guid ManagerId) : ICommand<Result<RestaurantOrderDto>>;

public sealed class QuoteLoghmechiCourierQueryValidator : AbstractValidator<QuoteLoghmechiCourierQuery>
{
    public QuoteLoghmechiCourierQueryValidator()
    {
        RuleFor(query => query.OrderId).NotEmpty();
        RuleFor(query => query.ManagerId).NotEmpty();
    }
}

public sealed class RequestLoghmechiCourierCommandValidator : AbstractValidator<RequestLoghmechiCourierCommand>
{
    public RequestLoghmechiCourierCommandValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.ManagerId).NotEmpty();
        RuleFor(command => command.Acknowledged).Equal(true);
    }
}

public sealed class ShipOwnCourierCommandValidator : AbstractValidator<ShipOwnCourierCommand>
{
    public ShipOwnCourierCommandValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.ManagerId).NotEmpty();
    }
}

public sealed class CourierRescueHandler(IRestaurantCatalog catalog, IRestaurantOrderStore reads,
    ICourierRescueOrderStore orders, ICourierRescueQuoteStore quotes, IPartnerTerms terms, TimeProvider clock)
    : IQueryHandler<QuoteLoghmechiCourierQuery, Result<CourierRescueQuoteDto>>,
        ICommandHandler<RequestLoghmechiCourierCommand, Result<RestaurantOrderDto>>,
        ICommandHandler<ShipOwnCourierCommand, Result<RestaurantOrderDto>>
{
    public async ValueTask<Result<CourierRescueQuoteDto>> Handle(QuoteLoghmechiCourierQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await RestaurantAsync(query.ManagerId, cancellationToken) is not { } restaurantId)
        {
            return CommonErrors.Forbidden;
        }

        var order = await reads.FindOwnedAsync(query.OrderId, restaurantId, cancellationToken);
        if (order is null)
        {
            return CommonErrors.NotFound;
        }

        if (!order.CanRequestLoghmechiCourier())
        {
            return OrderingErrors.InvalidTransition;
        }

        var restaurant = await catalog.GetForCheckoutAsync(restaurantId, cancellationToken);
        if (restaurant is null)
        {
            return CommonErrors.Forbidden;
        }

        var termsVersion = await terms.GetCurrentVersionAsync(cancellationToken);
        if (string.IsNullOrEmpty(termsVersion))
        {
            return OrderingErrors.PartnerTermsUnavailable;
        }

        var fee = restaurant.LoghmechiFeeAt(order.Address.Location, order.RestaurantLocation);
        var quote = new CourierRescueQuoteDto(Ids.New().ToString("N"), order.DeliveryFee, fee,
            Math.Max(0, fee - order.DeliveryFee), termsVersion, clock.GetUtcNow().AddMinutes(5));
        var issued = await quotes.IssueAsync(new CourierRescueQuote(order.Id, restaurantId, quote), cancellationToken);
        return issued.IsFailure ? issued.Error : quote;
    }

    public async ValueTask<Result<RestaurantOrderDto>> Handle(RequestLoghmechiCourierCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!command.Acknowledged)
        {
            return CommonErrors.BadRequest;
        }

        if (await RestaurantAsync(command.ManagerId, cancellationToken) is not { } restaurantId)
        {
            return CommonErrors.Forbidden;
        }

        var order = await orders.LockOwnedAsync(command.OrderId, restaurantId, cancellationToken);
        if (order is null)
        {
            return CommonErrors.NotFound;
        }

        if (!Guid.TryParseExact(command.QuoteId, "N", out var quoteId) || order.CourierRescueQuoteId == quoteId)
        {
            return OrderingErrors.QuoteExpired;
        }

        var quote = await quotes.FindAsync(restaurantId, quoteId, cancellationToken);
        var now = clock.GetUtcNow();
        if (quote is null || quote.OrderId != order.Id || quote.RestaurantId != restaurantId || quote.View.ExpiresAt <= now)
        {
            return OrderingErrors.QuoteExpired;
        }

        var requested = order.RequestLoghmechiCourier(quote.View.Difference, now, quoteId, quote.View.TermsVersion);
        return requested.IsFailure ? requested.Error : order.ToDto();
    }

    public async ValueTask<Result<RestaurantOrderDto>> Handle(ShipOwnCourierCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await RestaurantAsync(command.ManagerId, cancellationToken) is not { } restaurantId)
        {
            return CommonErrors.Forbidden;
        }

        var order = await orders.LockOwnedAsync(command.OrderId, restaurantId, cancellationToken);
        if (order is null)
        {
            return CommonErrors.NotFound;
        }

        var result = order.ShipOwnCourier(clock.GetUtcNow());
        return result.IsFailure ? result.Error : order.ToDto();
    }

    private async Task<Guid?> RestaurantAsync(Guid managerId, CancellationToken ct)
        => await catalog.RestaurantOfManagerAsync(managerId, ct) is { } restaurantId
            && await catalog.IsVisibleAsync(restaurantId, ct) ? restaurantId : null;
}

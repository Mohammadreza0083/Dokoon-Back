using System.Text.Json.Serialization;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.Admin;

public static class AdminOrderPermissions
{
    public const string Read = "orders.view";
    public const string Manage = "orders.manage";
    public const string ManageReports = "orders.reports.manage";
}

public sealed record AdminOrderFilter(Guid? CityId, string? Search, string? Status, string? FulfillmentType,
    string? DeliveryProvider, Guid? RestaurantId, DateOnly? From, DateOnly? To, int Page, int PageSize);
public sealed record ListAdminOrders(Guid ActorUserId, AdminOrderFilter Filter) : IQuery<Result<AdminOrderPage>>, IAdminRequest
{
    public string Permission => AdminOrderPermissions.Read;
}
public sealed record GetAdminOrder(Guid ActorUserId, Guid Id) : IQuery<Result<AdminOrderDetail>>, IAdminRequest
{
    public string Permission => AdminOrderPermissions.Read;
}
public sealed record ListLiveAdminOrders(Guid ActorUserId, Guid? CityId, Guid? BrowserSessionId = null)
    : IQuery<Result<AdminLiveOrders>>, IAdminRequest
{
    public string Permission => AdminOrderPermissions.Read;
}
public sealed record GetAdminOrderLimits(Guid ActorUserId) : IQuery<Result<AdminOrderLimits>>, IAdminRequest
{
    public string Permission => AdminOrderPermissions.Read;
}

public sealed class ListAdminOrdersValidator : AbstractValidator<ListAdminOrders>
{
    public ListAdminOrdersValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.Filter.CityId).NotEqual(Guid.Empty);
        RuleFor(x => x.Filter.RestaurantId).NotEqual(Guid.Empty);
        RuleFor(x => x.Filter.Search).MaximumLength(100);
        RuleFor(x => x.Filter.Status).Must(status => status is null || AdminOrderText.ValidStatus(status));
        RuleFor(x => x.Filter.FulfillmentType).Must(value => value is null or "DELIVERY" or "PICKUP");
        RuleFor(x => x.Filter.DeliveryProvider).Must(value => value is null or "DOKOON" or "RESTAURANT");
        RuleFor(x => x.Filter.From).Must(value => value is null || value >= new DateOnly(2000, 1, 1));
        RuleFor(x => x.Filter.To).Must(value => value is null || value < DateOnly.MaxValue);
        RuleFor(x => x.Filter.To).Must((request, to) => to is null || request.Filter.From is null || to >= request.Filter.From);
        RuleFor(x => x.Filter.Page).InclusiveBetween(1, 100_000);
        RuleFor(x => x.Filter.PageSize).InclusiveBetween(1, 100);
    }
}
public sealed class GetAdminOrderValidator : AbstractValidator<GetAdminOrder>
{
    public GetAdminOrderValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.Id).NotEmpty();
    }
}
public sealed class ListLiveAdminOrdersValidator : AbstractValidator<ListLiveAdminOrders>
{
    public ListLiveAdminOrdersValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.CityId).NotEqual(Guid.Empty);
        RuleFor(x => x.BrowserSessionId).NotEqual(Guid.Empty);
    }
}
public sealed class GetAdminOrderLimitsValidator : AbstractValidator<GetAdminOrderLimits>
{
    public GetAdminOrderLimitsValidator() => RuleFor(x => x.ActorUserId).NotEmpty();
}

public sealed record AdminNamedEntity(Guid Id, string Name);
public sealed record AdminOrderRow(Guid Id, string Number, DateTimeOffset CreatedAt, AdminNamedEntity Restaurant,
    string CustomerPhone, string Status, string FulfillmentType, string? DeliveryProvider, string PayMethod, long Total);
public sealed record AdminOrderPage(int Page, int PageSize, int Total, IReadOnlyList<AdminOrderRow> Items);
public sealed record AdminLiveOrder(Guid Id, string Number, AdminNamedEntity Restaurant, string Status,
    string FulfillmentType, string? DeliveryProvider, DateTimeOffset StageSince, string PaymentState,
    int Attempts, long Total, bool CourierAssigned, bool CustomerUnreachable, OrderDispatchSearch? Dispatch = null);
public sealed record AdminLiveOrders(DateTimeOffset ServerTime, IReadOnlyList<AdminLiveOrder> Items,
    [property: JsonIgnore] Guid? AssignedCityId = null);
public sealed record AdminOrderLimits(int PaymentUnknownMin, int RestaurantMin, int CourierMin, int CustomerMin);

public interface IAdminOrderStore
{
    Task<AdminOrderPage> ListAsync(Guid? cityId, AdminOrderFilter filter, CancellationToken ct);
    Task<IReadOnlyList<Order>> LiveAsync(Guid? cityId, int take, CancellationToken ct);
    Task<Order?> GetAsync(Guid id, Guid? cityId, bool tracked, CancellationToken ct);
    Task<IReadOnlyList<AdminOrderCall>> CallsAsync(Guid orderId, CancellationToken ct);
    void AddCall(AdminOrderCall call);
}

public sealed class AdminOrderQueries(IAdminCityScope scopes, IAdminOrderStore store, AdminOrderPresentation presentation,
    TimeProvider clock, IAdminBrowserSessionStatus browserSessions)
    : IQueryHandler<ListAdminOrders, Result<AdminOrderPage>>,
      IQueryHandler<GetAdminOrder, Result<AdminOrderDetail>>,
      IQueryHandler<ListLiveAdminOrders, Result<AdminLiveOrders>>,
      IQueryHandler<GetAdminOrderLimits, Result<AdminOrderLimits>>
{
    public async ValueTask<Result<AdminOrderPage>> Handle(ListAdminOrders request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        return await store.ListAsync(scope.CityId ?? request.Filter.CityId, request.Filter, cancellationToken);
    }

    public async ValueTask<Result<AdminOrderDetail>> Handle(GetAdminOrder request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var order = await store.GetAsync(request.Id, scope.CityId, tracked: false, cancellationToken);
        return order is null ? CommonErrors.NotFound : await presentation.DetailAsync(order, cancellationToken);
    }

    public async ValueTask<Result<AdminLiveOrders>> Handle(ListLiveAdminOrders request, CancellationToken cancellationToken)
    {
        if (request.BrowserSessionId is { } sessionId
            && !await browserSessions.IsActiveAsync(request.ActorUserId, sessionId, cancellationToken))
        {
            return CommonErrors.Unauthorized;
        }

        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        const int maxLiveOrders = 500;
        var now = clock.GetUtcNow();
        var rows = await store.LiveAsync(scope.CityId ?? request.CityId, maxLiveOrders, cancellationToken);
        var items = await presentation.LiveAsync(rows, cancellationToken);
        return new AdminLiveOrders(now, items, scope.CityId);
    }

    public async ValueTask<Result<AdminOrderLimits>> Handle(GetAdminOrderLimits request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        return scope is null ? CommonErrors.Forbidden : new AdminOrderLimits(5, 3, 5, 10);
    }
}

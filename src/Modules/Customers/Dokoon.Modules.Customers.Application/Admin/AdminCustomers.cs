using System.Text.Json.Serialization;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Customers.Domain.Profiles;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Customers.Application.Admin;

public sealed record AdminCustomerRow(Guid Id, string Name, string Phone, int Orders, long TotalSpent, string Status,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CityId);
public sealed record AdminCustomerPage(IReadOnlyList<AdminCustomerRow> Items, int Page, int PageSize, int Total);
public sealed record AdminCustomerProfile(Guid Id, string Name, string Phone, int Orders, long TotalSpent, string Status,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CityId,
    string CityName, IReadOnlyList<AdminCustomerOrder> RecentOrders);
public sealed record AdminCustomerOrderRow(Guid Id, DateTimeOffset OpenedAt, string Status, long Total);
public sealed record AdminCustomerOrderPage(IReadOnlyList<AdminCustomerOrderRow> Items, string? NextCursor);

public sealed record ListAdminCustomerOrdersQuery(Guid ActorUserId, Guid CustomerId, string? Cursor, int Limit)
    : IQuery<Result<AdminCustomerOrderPage>>, IAdminRequest
{
    public string Permission => ListAdminCustomersQuery.RequiredPermission;
}

public sealed class ListAdminCustomerOrdersValidator : AbstractValidator<ListAdminCustomerOrdersQuery>
{
    public ListAdminCustomerOrdersValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.CustomerId).NotEmpty();
        RuleFor(x => x.Cursor).MaximumLength(128).Must(cursor => cursor is null || Guid.TryParseExact(cursor, "D", out _));
        RuleFor(x => x.Limit).InclusiveBetween(1, 100);
    }
}

public sealed record AdminCustomerDeletionRequest(Guid Id, DateTimeOffset RequestedAt);

public sealed record ListAdminCustomersQuery(Guid ActorUserId, Guid? CityId, string? Search, string? Status, int Page, int PageSize)
    : IQuery<Result<AdminCustomerPage>>, IAdminRequest
{
    public const string RequiredPermission = "users.view";
    public string Permission => RequiredPermission;
}

public sealed record GetAdminCustomerQuery(Guid ActorUserId, Guid CustomerId) : IQuery<Result<AdminCustomerProfile>>, IAdminRequest
{
    public string Permission => ListAdminCustomersQuery.RequiredPermission;
}

public sealed record ChangeCustomerBlockCommand(Guid ActorUserId, Guid CustomerId, bool? Blocked, DateTimeOffset? BlockedUntil,
    string Reason, string Password) : ICommand<Result<AdminCustomerProfile>>, IAdminRequest
{
    public const string RequiredPermission = "users.ban";
    public string Permission => RequiredPermission;
    public override string ToString() => nameof(ChangeCustomerBlockCommand);
}

public sealed record RequestCustomerDeletionCommand(Guid ActorUserId, Guid CustomerId, string Reason, string Password)
    : ICommand<Result<AdminCustomerDeletionRequest>>, IAdminRequest
{
    public string Permission => ChangeCustomerBlockCommand.RequiredPermission;
    public override string ToString() => nameof(RequestCustomerDeletionCommand);
}

public sealed class ListAdminCustomersValidator : AbstractValidator<ListAdminCustomersQuery>
{
    public ListAdminCustomersValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.CityId).NotEqual(Guid.Empty);
        RuleFor(x => x.Search).MaximumLength(100);
        RuleFor(x => x.Status).Must(status => status is null or "active" or "blocked");
        RuleFor(x => x.Page).InclusiveBetween(1, int.MaxValue / 100);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
    }
}

public sealed class GetAdminCustomerValidator : AbstractValidator<GetAdminCustomerQuery>
{
    public GetAdminCustomerValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.CustomerId).NotEmpty();
    }
}

public sealed class ChangeCustomerBlockValidator : AbstractValidator<ChangeCustomerBlockCommand>
{
    public ChangeCustomerBlockValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.CustomerId).NotEmpty();
        RuleFor(x => x.Blocked).NotNull();
        RuleFor(x => x.Reason).Cascade(CascadeMode.Stop).NotEmpty().MaximumLength(500).Must(reason => reason.Trim().Length >= 10);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(128);
    }
}

public sealed class RequestCustomerDeletionValidator : AbstractValidator<RequestCustomerDeletionCommand>
{
    public RequestCustomerDeletionValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.CustomerId).NotEmpty();
        RuleFor(x => x.Reason).Cascade(CascadeMode.Stop).NotEmpty().MaximumLength(500).Must(reason => reason.Trim().Length >= 10);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(128);
    }
}

public sealed record AdminCustomerSearch(Guid? CityId, string? Name, Guid? MobileOwner, bool? Blocked, int Skip, int Take,
    DateTimeOffset Now);
public sealed record AdminCustomerSearchResult(IReadOnlyList<CustomerProfile> Items, int Total);

public interface IAdminCustomerStore
{
    Task<AdminCustomerSearchResult> SearchAsync(AdminCustomerSearch search, CancellationToken ct);
    Task<CustomerProfile?> GetAsync(Guid customerId, Guid? cityId, bool forUpdate, CancellationToken ct);
    Task<CustomerAdminAction?> GetDeletionRequestAsync(Guid customerId, CancellationToken ct);
    void AddAction(CustomerAdminAction action);
}

public sealed class AdminCustomerQueries(IAdminCityScope cities, IAdminCustomerStore customers, IAdminCustomerDirectory directory,
    IAdminCustomerOrders orders, AdminCustomerProjection projection, TimeProvider clock)
    : IQueryHandler<ListAdminCustomersQuery, Result<AdminCustomerPage>>,
        IQueryHandler<GetAdminCustomerQuery, Result<AdminCustomerProfile>>,
        IQueryHandler<ListAdminCustomerOrdersQuery, Result<AdminCustomerOrderPage>>
{
    public async ValueTask<Result<AdminCustomerPage>> Handle(ListAdminCustomersQuery query, CancellationToken cancellationToken)
    {
        var scope = await cities.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var now = clock.GetUtcNow();
        var searchText = query.Search?.Trim();
        var mobile = PhoneNumber.Create(searchText ?? string.Empty);
        var owner = mobile.IsSuccess ? await directory.FindByMobileAsync(mobile.Value.Value, cancellationToken) : null;
        if (mobile.IsSuccess && owner is null)
        {
            return new AdminCustomerPage([], query.Page, query.PageSize, 0);
        }

        var city = scope.CityId ?? query.CityId;
        bool? blocked = query.Status is null ? null : query.Status == "blocked";
        var result = await customers.SearchAsync(new AdminCustomerSearch(city, mobile.IsSuccess ? null : searchText, owner,
            blocked, (query.Page - 1) * query.PageSize, query.PageSize, now), cancellationToken);
        var ids = result.Items.Select(x => x.Id).ToArray();
        var contacts = await directory.GetMaskedMobilesAsync(ids, cancellationToken);
        var totals = await orders.TotalsAsync(ids, city, cancellationToken);
        var rows = result.Items.Select(item => AdminCustomerProjection.Row(item, now,
            contacts.GetValueOrDefault(item.Id), totals.GetValueOrDefault(item.Id))).ToArray();
        return new AdminCustomerPage(rows, query.Page, query.PageSize, result.Total);
    }

    public async ValueTask<Result<AdminCustomerOrderPage>> Handle(ListAdminCustomerOrdersQuery query, CancellationToken cancellationToken)
    {
        var scope = await cities.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        if (await customers.GetAsync(query.CustomerId, scope.CityId, false, cancellationToken) is null)
        {
            return CommonErrors.NotFound;
        }

        var cursor = Guid.TryParseExact(query.Cursor, "D", out var lastId) ? lastId : (Guid?)null;
        var rows = await orders.ListAsync(query.CustomerId, scope.CityId, cursor, query.Limit + 1, cancellationToken);
        var page = rows.Take(query.Limit).Select(o => new AdminCustomerOrderRow(o.Id, o.CreatedAt, o.StatusLabel, o.Total)).ToArray();
        return new AdminCustomerOrderPage(page, rows.Count > query.Limit ? page[^1].Id.ToString() : null);
    }

    public async ValueTask<Result<AdminCustomerProfile>> Handle(GetAdminCustomerQuery query, CancellationToken cancellationToken)
    {
        var scope = await cities.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var customer = await customers.GetAsync(query.CustomerId, scope.CityId, false, cancellationToken);
        if (customer is null)
        {
            return CommonErrors.NotFound;
        }

        return await projection.ProfileAsync(customer, scope.CityId, clock.GetUtcNow(), cancellationToken);
    }
}

public sealed class AdminCustomerProjection(IAdminCustomerDirectory directory, IAdminCustomerOrders orders, IPublicCityNames cities)
{
    public async Task<AdminCustomerProfile> ProfileAsync(CustomerProfile customer, Guid? scope, DateTimeOffset now, CancellationToken ct)
    {
        var contacts = await directory.GetMaskedMobilesAsync([customer.Id], ct);
        var totals = await orders.TotalsAsync([customer.Id], scope, ct);
        var row = Row(customer, now, contacts.GetValueOrDefault(customer.Id), totals.GetValueOrDefault(customer.Id));
        var name = customer.CityId is { } cityId ? await cities.GetNameAsync(cityId, ct) : null;
        var recent = await orders.ListAsync(customer.Id, scope, null, 10, ct);
        return new AdminCustomerProfile(row.Id, row.Name, row.Phone, row.Orders, row.TotalSpent, row.Status, row.CityId,
            name ?? string.Empty, recent);
    }

    internal static AdminCustomerRow Row(CustomerProfile profile, DateTimeOffset now, string? phone, AdminCustomerOrderTotals? totals)
        => new(profile.Id, profile.Name ?? string.Empty, phone ?? string.Empty, totals?.Count ?? 0, totals?.TotalSpent ?? 0,
            profile.CanPlaceOrder(now) ? "ACTIVE" : "BLOCKED", profile.CityId);
}

public sealed class AdminCustomerCommands(IAdminCityScope cities, IAdminRiskConfirmation risk, IAdminCustomerStore customers,
    AdminCustomerProjection projection, TimeProvider clock)
    : ICommandHandler<ChangeCustomerBlockCommand, Result<AdminCustomerProfile>>,
        ICommandHandler<RequestCustomerDeletionCommand, Result<AdminCustomerDeletionRequest>>
{
    public async ValueTask<Result<AdminCustomerProfile>> Handle(ChangeCustomerBlockCommand command, CancellationToken cancellationToken)
    {
        var access = await ConfirmAsync(command.ActorUserId, command.Password, cancellationToken);
        if (access.IsFailure)
        {
            return access.Error;
        }

        var customer = await customers.GetAsync(command.CustomerId, access.Value.CityId, true, cancellationToken);
        if (customer is null)
        {
            return CommonErrors.NotFound;
        }

        var now = clock.GetUtcNow();
        var before = !customer.CanPlaceOrder(now);
        var blocked = command.Blocked.GetValueOrDefault();
        var change = customer.ChangeOrderBlock(blocked, command.BlockedUntil, now);
        if (change.IsFailure)
        {
            return change.Error;
        }

        customers.AddAction(CustomerAdminAction.Record(customer.Id, command.ActorUserId,
            blocked ? CustomerAdminAction.Block : CustomerAdminAction.Unblock, command.Reason.Trim(), now, before, command.BlockedUntil));
        return await projection.ProfileAsync(customer, access.Value.CityId, now, cancellationToken);
    }

    public async ValueTask<Result<AdminCustomerDeletionRequest>> Handle(RequestCustomerDeletionCommand command, CancellationToken cancellationToken)
    {
        var access = await ConfirmAsync(command.ActorUserId, command.Password, cancellationToken);
        if (access.IsFailure)
        {
            return access.Error;
        }

        var customer = await customers.GetAsync(command.CustomerId, access.Value.CityId, true, cancellationToken);
        if (customer is null)
        {
            return CommonErrors.NotFound;
        }

        var existing = await customers.GetDeletionRequestAsync(customer.Id, cancellationToken);
        if (existing is not null)
        {
            return new AdminCustomerDeletionRequest(existing.Id, existing.OccurredAt);
        }

        var action = CustomerAdminAction.Record(customer.Id, command.ActorUserId, CustomerAdminAction.RequestDeletion,
            command.Reason.Trim(), clock.GetUtcNow());
        customers.AddAction(action);
        return new AdminCustomerDeletionRequest(action.Id, action.OccurredAt);
    }

    private async Task<Result<AdminCityScope>> ConfirmAsync(Guid actor, string password, CancellationToken ct)
    {
        var scope = await cities.GetAsync(actor, ct);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var confirmation = await risk.VerifyAsync(actor, password, ct);
        return confirmation.IsSuccess ? scope : confirmation.Error;
    }
}

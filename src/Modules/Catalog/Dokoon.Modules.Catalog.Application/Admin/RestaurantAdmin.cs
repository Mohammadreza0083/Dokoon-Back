using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Dokoon.Modules.Finance.Contracts;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Catalog.Application.Admin;

public static class RestaurantAdminPolicy
{
    public const string Partners = "partners.review";
    public const string Finance = "payments.manage";
}

public interface IAdminRestaurants
{
    Task<(int Total, IReadOnlyList<Restaurant> Rows)> ListAsync(Guid? cityId, string? status, string? search,
        DateTimeOffset now, int skip, int take, CancellationToken ct);
    Task<Restaurant?> FindAsync(Guid id, Guid? cityId, bool track, CancellationToken ct);
    Task<IReadOnlyList<AdminMenuCategory>> CategoriesAsync(Guid restaurantId, CancellationToken ct);
    Task<(int Total, IReadOnlyList<AdminFinanceOverrideRow> Rows)> ListFinanceOverridesAsync(string? search, int skip, int take,
        CancellationToken ct);
}

public sealed record AdminMenuCategory(string Category, int Count);
public sealed record AdminRestaurantStats(int Orders30d, long Revenue30d);
public sealed record FinanceOverrides(decimal? CommissionRate, long? DebtCap);
public sealed record AdminRestaurantRow(Guid Id, string Name, string Owner, double? Rating, int Orders30d, string Status,
    bool Online, Guid CityId);
public sealed record AdminRestaurantPage(int Page, int PageSize, int Total, IReadOnlyList<AdminRestaurantRow> Items);
public sealed record AdminRestaurantProfile(Guid Id, string Name, string Owner, double? Rating, int Orders30d, string Status,
    bool Online, Guid CityId, string Phone, string CityName, string? ShebaMasked, IReadOnlyList<AdminMenuCategory> Menu,
    AdminRestaurantStats Stats, FinanceOverrides Finance, decimal DefaultCommissionRate);

public sealed record ListAdminRestaurantsQuery(Guid ActorUserId, Guid? CityId, string? Status, string? Search, int Page, int PageSize)
    : IQuery<Result<AdminRestaurantPage>>, IAdminRequest
{
    public string Permission => RestaurantAdminPolicy.Partners;
}

public sealed record GetAdminRestaurantQuery(Guid ActorUserId, Guid Id) : IQuery<Result<AdminRestaurantProfile>>, IAdminRequest
{
    public string Permission => RestaurantAdminPolicy.Partners;
}

public sealed record SuspendAdminRestaurantCommand(Guid ActorUserId, Guid Id, bool? Suspended, string? Reason, string? Password)
    : ICommand<Result<AdminRestaurantProfile>>, IAdminRequest
{
    public string Permission => RestaurantAdminPolicy.Partners;
}

public sealed record SetRestaurantFinanceCommand(Guid ActorUserId, Guid Id, decimal? CommissionRate, long? DebtCap,
    string? Reason, string? Password) : ICommand<Result<FinanceOverrides>>, IAdminRequest
{
    public string Permission => RestaurantAdminPolicy.Finance;
}

public sealed class ListAdminRestaurantsQueryValidator : AbstractValidator<ListAdminRestaurantsQuery>
{
    public ListAdminRestaurantsQueryValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.CityId).NotEqual(Guid.Empty);
        RuleFor(query => query.Search).MaximumLength(100);
        RuleFor(query => query.Status).Must(status => status is null or "online" or "active" or "suspended");
        RuleFor(query => query.Page).InclusiveBetween(1, int.MaxValue / 100);
        RuleFor(query => query.PageSize).InclusiveBetween(1, 100);
    }
}

public sealed class GetAdminRestaurantQueryValidator : AbstractValidator<GetAdminRestaurantQuery>
{
    public GetAdminRestaurantQueryValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.Id).NotEmpty();
    }
}

public sealed class SuspendAdminRestaurantCommandValidator : AbstractValidator<SuspendAdminRestaurantCommand>
{
    public SuspendAdminRestaurantCommandValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Suspended).NotNull();
        RuleFor(command => command.Reason).Must(reason => reason?.Trim().Length is >= 10 and <= 500);
        RuleFor(command => command.Password).NotEmpty().MaximumLength(128);
    }
}

public sealed class SetRestaurantFinanceCommandValidator : AbstractValidator<SetRestaurantFinanceCommand>
{
    public SetRestaurantFinanceCommandValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.CommissionRate).Must(rate => rate is null or (>= 0 and <= 100)
            && (rate is null || decimal.Round(rate.Value, 1) == rate));
        RuleFor(command => command.DebtCap).GreaterThanOrEqualTo(0);
        RuleFor(command => command.Reason).Must(reason => reason?.Trim().Length is >= 10 and <= 500);
        RuleFor(command => command.Password).NotEmpty().MaximumLength(128);
    }
}

public sealed class RestaurantAdminHandler(IAdminCityScope scopes, IAdminRiskConfirmation risk, IAdminRestaurants store,
    IRestaurantOrderVolumes orders, IRestaurantPayoutInfo payout, IUserDirectory users, IPublicCityNames cities,
    IAdminAuditLog audit, IGlobalFinancePolicy finance, TimeProvider clock)
    : IQueryHandler<ListAdminRestaurantsQuery, Result<AdminRestaurantPage>>,
      IQueryHandler<GetAdminRestaurantQuery, Result<AdminRestaurantProfile>>,
      ICommandHandler<SuspendAdminRestaurantCommand, Result<AdminRestaurantProfile>>,
      ICommandHandler<SetRestaurantFinanceCommand, Result<FinanceOverrides>>
{
    public async ValueTask<Result<AdminRestaurantPage>> Handle(ListAdminRestaurantsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var scope = await scopes.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var now = clock.GetUtcNow();
        var (total, rows) = await store.ListAsync(scope.CityId ?? query.CityId, query.Status, query.Search?.Trim(), now,
            (query.Page - 1) * query.PageSize, query.PageSize, cancellationToken);
        var volumes = await orders.SinceAsync(rows.Select(row => row.Id).ToArray(), now.AddDays(-30), cancellationToken);
        var items = new List<AdminRestaurantRow>(rows.Count);
        foreach (var row in rows)
        {
            var owner = MaskPhone(await users.PhoneOfAsync(row.ManagerUserId, cancellationToken));
            items.Add(Map(row, owner, volumes.GetValueOrDefault(row.Id)?.Orders ?? 0, now));
        }

        return new AdminRestaurantPage(query.Page, query.PageSize, total, items);
    }

    public async ValueTask<Result<AdminRestaurantProfile>> Handle(GetAdminRestaurantQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var restaurant = await FindAsync(query.ActorUserId, query.Id, track: false, requireGlobal: false, cancellationToken);
        return restaurant.IsFailure ? restaurant.Error : await ProfileAsync(restaurant.Value, cancellationToken);
    }

    public async ValueTask<Result<AdminRestaurantProfile>> Handle(SuspendAdminRestaurantCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var restaurant = await FindAsync(command.ActorUserId, command.Id, track: true, requireGlobal: false, cancellationToken);
        if (restaurant.IsFailure)
        {
            return restaurant.Error;
        }

        var confirmed = await risk.VerifyAsync(command.ActorUserId, command.Password!, cancellationToken);
        if (confirmed.IsFailure)
        {
            return confirmed.Error;
        }

        if (command.Suspended == true)
        {
            restaurant.Value.Suspend();
        }
        else
        {
            restaurant.Value.Activate();
        }

        await audit.WriteAsync(command.ActorUserId, command.Suspended == true ? "restaurant.suspended" : "restaurant.reinstated",
            command.Id.ToString(), cancellationToken);
        return await ProfileAsync(restaurant.Value, cancellationToken);
    }

    public async ValueTask<Result<FinanceOverrides>> Handle(SetRestaurantFinanceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var restaurant = await FindAsync(command.ActorUserId, command.Id, track: true, requireGlobal: true, cancellationToken);
        if (restaurant.IsFailure)
        {
            return restaurant.Error;
        }

        var confirmed = await risk.VerifyAsync(command.ActorUserId, command.Password!, cancellationToken);
        if (confirmed.IsFailure)
        {
            return confirmed.Error;
        }

        var changed = restaurant.Value.SetFinanceOverrides(command.CommissionRate, command.DebtCap);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        await audit.WriteAsync(command.ActorUserId, "restaurant.finance.overrides.updated", command.Id.ToString(), cancellationToken);
        return Overrides(restaurant.Value);
    }

    private async ValueTask<Result<Restaurant>> FindAsync(Guid actor, Guid id, bool track, bool requireGlobal, CancellationToken ct)
    {
        var scope = await scopes.GetAsync(actor, ct);
        if (scope is null || requireGlobal && scope.CityId is not null)
        {
            return CommonErrors.Forbidden;
        }

        var restaurant = await store.FindAsync(id, scope.CityId, track, ct);
        return restaurant is null ? CommonErrors.NotFound : restaurant;
    }

    private async ValueTask<AdminRestaurantProfile> ProfileAsync(Restaurant restaurant, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var cityName = await cities.GetNameAsync(restaurant.CityId, ct);
        var account = await payout.ForManagerAsync(restaurant.ManagerUserId, ct);
        var menu = await store.CategoriesAsync(restaurant.Id, ct);
        var volumes = await orders.SinceAsync([restaurant.Id], now.AddDays(-30), ct);
        var volume = volumes.GetValueOrDefault(restaurant.Id) ?? new RestaurantOrderVolume(0, 0);
        var owner = MaskPhone(await users.PhoneOfAsync(restaurant.ManagerUserId, ct));
        var row = Map(restaurant, owner, volume.Orders, now);
        return new AdminRestaurantProfile(row.Id, row.Name, row.Owner, row.Rating, row.Orders30d, row.Status, row.Online, row.CityId,
            MaskPhone(restaurant.Phone), cityName ?? "", account?.ShebaMasked, menu, new AdminRestaurantStats(volume.Orders, volume.Revenue),
            Overrides(restaurant), (await finance.ReadAsync(ct)).DefaultCommissionRate);
    }

    private static AdminRestaurantRow Map(Restaurant restaurant, string owner, int count, DateTimeOffset now)
        => new(restaurant.Id, restaurant.Name, owner, restaurant.ReviewCount == 0 ? null : restaurant.Rating, count,
            restaurant.Status == RestaurantStatus.Suspended ? "SUSPENDED" : "ACTIVE", restaurant.IsOpenAt(now), restaurant.CityId);

    private static FinanceOverrides Overrides(Restaurant restaurant) => new(restaurant.CommissionRateOverride, restaurant.DebtCapOverride);

    private static string MaskPhone(string? phone) => phone is { Length: >= 4 } ? $"*******{phone[^4..]}" : "";
}

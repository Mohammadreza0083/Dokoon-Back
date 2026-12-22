using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Finance.Application;

public sealed record DashboardTiles(int OrdersToday, long RevenueToday, int RestaurantsOnline, int RestaurantsTotal,
    int CouriersOnline, int CouriersTotal);
public sealed record DashboardHour(int Hour, int Orders);
public sealed record DashboardRestaurant(Guid Id, string Name, int Orders);
public sealed record DashboardAlert(string Code, string Title, string Text, string Tone, string Screen);
public sealed record DashboardDto(DateTimeOffset UpdatedAt, DashboardTiles Tiles, IReadOnlyList<DashboardHour> Hourly,
    IReadOnlyList<DashboardRestaurant> TopRestaurants, IReadOnlyList<DashboardAlert> Alerts);

public sealed record GetAdminDashboardQuery(Guid ActorUserId, Guid? CityId) : IQuery<Result<DashboardDto>>, IAdminRequest
{
    public string? Permission => null;
}

public sealed class GetAdminDashboardQueryValidator : AbstractValidator<GetAdminDashboardQuery>
{
    public GetAdminDashboardQueryValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.CityId).NotEqual(Guid.Empty);
    }
}

public sealed class GetAdminDashboardHandler(IAdminCityScope scopes, IRestaurantFinanceScope restaurants,
    IDashboardCourierRoster roster, IDashboardCourierPresence presence, IDashboardOrderReads orders, TimeProvider clock)
    : IQueryHandler<GetAdminDashboardQuery, Result<DashboardDto>>
{
    private static readonly TimeZoneInfo Tehran = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");

    public async ValueTask<Result<DashboardDto>> Handle(GetAdminDashboardQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var scope = await scopes.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null || query.CityId is { } requested && !scope.Allows(requested))
        {
            return CommonErrors.Forbidden;
        }

        var cityId = scope.CityId ?? query.CityId;
        var approved = await roster.ApprovedUserIdsAsync(cityId, cancellationToken);
        // Do not return global or invented totals when the requested city has no roster source.
        if (approved is null)
        {
            return CommonErrors.Forbidden;
        }

        var now = clock.GetUtcNow();
        var localNow = TimeZoneInfo.ConvertTime(now, Tehran);
        var from = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(localNow.Date, Tehran));
        var byHour = new int[24];
        var byRestaurant = new Dictionary<Guid, DashboardRestaurant>();
        long revenue = 0;
        int count = 0;
        await foreach (var order in orders.StreamAsync(cityId, from, now).WithCancellation(cancellationToken))
        {
            count++;
            revenue += order.CollectedRevenue ?? 0;
            byHour[TimeZoneInfo.ConvertTime(order.PlacedAt, Tehran).Hour]++;
            var current = byRestaurant.GetValueOrDefault(order.RestaurantId);
            byRestaurant[order.RestaurantId] = new DashboardRestaurant(order.RestaurantId, order.RestaurantName, (current?.Orders ?? 0) + 1);
        }

        var first = Array.FindIndex(byHour, value => value > 0);
        var hourly = first < 0 ? [] : Enumerable.Range(first, localNow.Hour - first + 1)
            .Select(hour => new DashboardHour(hour, byHour[hour])).ToArray();
        var top = byRestaurant.Values.OrderByDescending(restaurant => restaurant.Orders).ThenBy(restaurant => restaurant.Id).Take(5).ToArray();

        var counts = await restaurants.CountsAsync(cityId, now, cancellationToken);
        var online = approved.Count == 0 ? 0 : await presence.OnlineAmongAsync(approved, cancellationToken);
        return new DashboardDto(now, new DashboardTiles(count, revenue, counts.Online, counts.Total, online, approved.Count),
            hourly, top, []);
    }
}

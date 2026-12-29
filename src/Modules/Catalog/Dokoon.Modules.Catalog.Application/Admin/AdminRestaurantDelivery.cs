using System.Text.Json.Serialization;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Dokoon.Modules.Finance.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Catalog.Application.Admin;

public sealed record RestaurantDeliveryValues(string? DeliveryProvider, long? OwnCourierFee, double? OwnCourierRadiusKm,
    bool? FallbackToLoghmechi)
{
    public static RestaurantDeliveryValues From(Restaurant restaurant)
    {
        ArgumentNullException.ThrowIfNull(restaurant);
        return restaurant.DefaultCourier switch
        {
            "own" => new("RESTAURANT", restaurant.OwnCourierFee, restaurant.OwnCourierRadiusKm, restaurant.FallbackToLoghmechi),
            "loghmechi" => new("LOGHMECHI", null, null, null),
            _ => new(null, null, null, null),
        };
    }
}

public sealed record RestaurantDeliveryActor(Guid Id, string Name);
public sealed record RestaurantDeliveryChange(Guid Id, DateTimeOffset At, RestaurantDeliveryActor Actor, string Action,
    string Target, RestaurantDeliveryValues Before, RestaurantDeliveryValues After,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Reason, string Ip,
    string ActionLabel, string TargetLabel)
{
    public static RestaurantDeliveryChange Record(Restaurant restaurant, RestaurantDeliveryValues before, RestaurantDeliveryValues after,
        RestaurantDeliveryActor actor, DateTimeOffset now, string? reason, string? ip)
        => new(Ids.New(), now, actor, "RESTAURANT_DELIVERY_CHANGED", $"restaurant:{restaurant.Id:D}", before, after, reason,
            ip ?? string.Empty, "\u062A\u063A\u06CC\u06CC\u0631 \u062A\u0646\u0638\u06CC\u0645\u0627\u062A \u062A\u062D\u0648\u06CC\u0644", restaurant.Name);
}

public interface IRestaurantDeliveryHistory
{
    Task<IReadOnlyList<RestaurantDeliveryChange>> ListAsync(Guid restaurantId, CancellationToken ct);
    void Add(Guid restaurantId, RestaurantDeliveryChange change);
}

public sealed record AdminRestaurantDelivery(string? DeliveryProvider, long? OwnCourierFee, double? OwnCourierRadiusKm,
    IReadOnlyList<RestaurantDeliveryChange> History);

public sealed record AdminRestaurantDeliveryInput(string? DeliveryProvider, long? OwnCourierFee, double? OwnCourierRadiusKm,
    string? Reason, string? Password)
{
    public override string ToString() => nameof(AdminRestaurantDeliveryInput);
}

public sealed record GetAdminRestaurantDelivery(Guid ActorUserId, Guid Id) : IQuery<Result<AdminRestaurantDelivery>>, IAdminRequest
{
    public string Permission => RestaurantAdminPolicy.Partners;
}

public sealed record SetAdminRestaurantDelivery(Guid ActorUserId, Guid Id, AdminRestaurantDeliveryInput Input, string? RemoteIpAddress)
    : ICommand<Result<AdminRestaurantDelivery>>, IAdminRequest
{
    public string Permission => RestaurantAdminPolicy.Partners;
}

public sealed record CheckAdminRestaurantDeliveryScope(Guid ActorUserId, Guid Id) : IQuery<Result<string>>, IAdminRequest
{
    public string Permission => RestaurantAdminPolicy.Partners;
}

public sealed class GetAdminRestaurantDeliveryValidator : AbstractValidator<GetAdminRestaurantDelivery>
{
    public GetAdminRestaurantDeliveryValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.Id).NotEmpty();
    }
}

public sealed class CheckAdminRestaurantDeliveryScopeValidator : AbstractValidator<CheckAdminRestaurantDeliveryScope>
{
    public CheckAdminRestaurantDeliveryScopeValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.Id).NotEmpty();
    }
}

public sealed class SetAdminRestaurantDeliveryValidator : AbstractValidator<SetAdminRestaurantDelivery>
{
    public SetAdminRestaurantDeliveryValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Input.DeliveryProvider).Must(provider => provider is "LOGHMECHI" or "RESTAURANT");
        RuleFor(command => command.Input.OwnCourierFee).GreaterThanOrEqualTo(0);
        RuleFor(command => command.Input.OwnCourierRadiusKm).Must(radius => radius is null || radius > 0 && double.IsFinite(radius.Value));
        RuleFor(command => command.Input.OwnCourierFee).NotNull().When(command => command.Input.DeliveryProvider == "RESTAURANT");
        RuleFor(command => command.Input.OwnCourierRadiusKm).NotNull().When(command => command.Input.DeliveryProvider == "RESTAURANT");
        RuleFor(command => command.Input.Reason).Must(reason => reason?.Trim().Length is >= 10 and <= 500);
        RuleFor(command => command.Input.Password).NotEmpty().MaximumLength(128);
        RuleFor(command => command.RemoteIpAddress).MaximumLength(64);
    }
}

public sealed class AdminRestaurantDeliveryHandler(IAdminCityScope scopes, IAdminRiskConfirmation risk, IAdminRestaurants restaurants,
    IRestaurantDeliveryHistory history, IAdminActorNames actors, TimeProvider clock, IGlobalFinancePolicy finance)
    : IQueryHandler<GetAdminRestaurantDelivery, Result<AdminRestaurantDelivery>>,
        IQueryHandler<CheckAdminRestaurantDeliveryScope, Result<string>>,
        ICommandHandler<SetAdminRestaurantDelivery, Result<AdminRestaurantDelivery>>
{
    public async ValueTask<Result<AdminRestaurantDelivery>> Handle(GetAdminRestaurantDelivery query, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var restaurant = await restaurants.FindAsync(query.Id, scope.CityId, track: false, cancellationToken);
        if (restaurant is null)
        {
            return CommonErrors.NotFound;
        }

        return ToDto(RestaurantDeliveryValues.From(restaurant), await history.ListAsync(restaurant.Id, cancellationToken));
    }

    public async ValueTask<Result<string>> Handle(CheckAdminRestaurantDeliveryScope query, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        return await restaurants.FindAsync(query.Id, scope.CityId, track: false, cancellationToken) is null
            ? CommonErrors.NotFound : scope.CityId?.ToString("D") ?? "global";
    }

    public async ValueTask<Result<AdminRestaurantDelivery>> Handle(SetAdminRestaurantDelivery command, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(command.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var restaurant = await restaurants.FindAsync(command.Id, scope.CityId, track: true, cancellationToken);
        if (restaurant is null)
        {
            return CommonErrors.NotFound;
        }

        var input = command.Input;
        var verified = await risk.VerifyAsync(command.ActorUserId, input.Password!, cancellationToken);
        if (verified.IsFailure)
        {
            return verified.Error;
        }

        var before = RestaurantDeliveryValues.From(restaurant);
        var own = input.DeliveryProvider == "RESTAURANT";
        if (own && (await finance.ReadAsync(cancellationToken)).OwnCourierLimits is { } limits
            && OwnCourierLimitValidation.AboveLimits(limits, input.OwnCourierFee, input.OwnCourierRadiusKm) is { Count: > 0 } fields)
        {
            return CommonErrors.Validation(fields);
        }

        var updated = restaurant.UpdateSettings(restaurant.AllowCash, restaurant.AllowExtras, restaurant.EtaMin, restaurant.EtaMax,
            own ? "own" : "loghmechi", ownCourierFee: own ? input.OwnCourierFee : null,
            ownCourierRadiusKm: own ? input.OwnCourierRadiusKm : null);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        var after = RestaurantDeliveryValues.From(restaurant);
        var changes = await history.ListAsync(restaurant.Id, cancellationToken);
        if (before != after)
        {
            var actor = new RestaurantDeliveryActor(command.ActorUserId, await actors.DisplayNameAsync(command.ActorUserId, cancellationToken));
            var change = RestaurantDeliveryChange.Record(restaurant, before, after, actor, clock.GetUtcNow(), input.Reason!.Trim(),
                command.RemoteIpAddress);
            history.Add(restaurant.Id, change);
            changes = [change, .. changes];
        }

        return ToDto(after, changes);
    }

    private static AdminRestaurantDelivery ToDto(RestaurantDeliveryValues delivery, IReadOnlyList<RestaurantDeliveryChange> history)
        => new(delivery.DeliveryProvider, delivery.OwnCourierFee, delivery.OwnCourierRadiusKm, history);
}

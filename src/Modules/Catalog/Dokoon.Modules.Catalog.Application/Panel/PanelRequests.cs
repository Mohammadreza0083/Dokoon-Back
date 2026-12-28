using System.Globalization;
using Dokoon.Modules.Catalog.Application.Admin;
using Dokoon.Modules.Catalog.Application.Discovery;
using Dokoon.Modules.Catalog.Domain;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Dokoon.Modules.Finance.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Catalog.Application.Panel;

public interface IManagedRestaurants
{
    Task<bool> ExistsAsync(Guid managerId, CancellationToken ct);
    Task<Restaurant?> FindAsync(Guid managerId, CancellationToken ct);
}

public sealed record RestaurantProfileInput(string? Name, string? Address, double? Lat, double? Lng);
public sealed record RestaurantOpenInput(bool? Open);
public sealed record RestaurantHourInput(int? Day, bool? Open, string? From, string? To);
public sealed record RestaurantSettingsInput(bool? AllowCash, bool? AllowExtras, int? EtaMin, int? EtaMax,
    string? DefaultCourier = null, string? DeliveryProvider = null, bool? FallbackToDokoon = null,
    long? OwnCourierFee = null, double? OwnCourierRadiusKm = null)
{
    public string? RequestedCourier => DeliveryProvider switch { "DOKOON" => "dokoon", "RESTAURANT" => "own", _ => DefaultCourier };
}
public sealed record RestaurantCourierAvailabilityInput(bool? Available);

public sealed record RestaurantProfileDto(Guid Id, string Name, string PhoneMasked, string Address, double Lat, double Lng,
    double Rating, int ReviewCount, bool Open, decimal CommissionPercent,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? ShebaMasked,
    bool PendingShebaChange, bool TermsAccepted, string TermsVersion);
public sealed record RestaurantOpenDto(bool Open);
public sealed record RestaurantHourDto(int Day, bool Open, string? From, string? To);
public sealed record RestaurantSettingsDto(bool AllowCash, bool AllowExtras, int EtaMin, int EtaMax, int AcceptTimeoutSec,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? DefaultCourier = null, string? DeliveryProvider = null, bool FallbackToDokoon = true,
    bool OwnCourierAvailableToday = true, DateTimeOffset? OwnCourierUnavailableUntil = null,
    long? OwnCourierFee = null, double? OwnCourierRadiusKm = null, OwnCourierLimits? OwnCourierLimits = null);

public sealed record GetPanelProfileQuery(Guid ManagerId) : IQuery<Result<RestaurantProfileDto>>;
public sealed record AcceptPanelTermsCommand(Guid ManagerId, string Version) : ICommand<Result<RestaurantProfileDto>>;

public sealed class AcceptPanelTermsValidator : AbstractValidator<AcceptPanelTermsCommand>
{
    public AcceptPanelTermsValidator()
    {
        RuleFor(command => command.ManagerId).NotEmpty();
        RuleFor(command => command.Version).NotEmpty().MaximumLength(32);
    }
}
public sealed record UpdatePanelProfileCommand(Guid ManagerId, RestaurantProfileInput Input) : ICommand<Result<RestaurantProfileDto>>;
public sealed record SetRestaurantOpenCommand(Guid ManagerId, RestaurantOpenInput Input) : ICommand<Result<RestaurantOpenDto>>;
public sealed record GetRestaurantHoursQuery(Guid ManagerId) : IQuery<Result<RestaurantHourDto[]>>;
public sealed record SetRestaurantHoursCommand(Guid ManagerId, RestaurantHourInput[] Input) : ICommand<Result<RestaurantHourDto[]>>;
public sealed record GetRestaurantSettingsQuery(Guid ManagerId) : IQuery<Result<RestaurantSettingsDto>>;
public sealed record SetRestaurantSettingsCommand(Guid ManagerId, RestaurantSettingsInput Input, string? RemoteIpAddress = null)
    : ICommand<Result<RestaurantSettingsDto>>;
public sealed record SetRestaurantCourierAvailabilityCommand(Guid ManagerId, RestaurantCourierAvailabilityInput Input)
    : ICommand<Result<RestaurantSettingsDto>>;

public sealed class SetRestaurantCourierAvailabilityValidator : AbstractValidator<SetRestaurantCourierAvailabilityCommand>
{
    public SetRestaurantCourierAvailabilityValidator()
    {
        RuleFor(command => command.ManagerId).NotEmpty();
        RuleFor(command => command.Input.Available).NotNull();
    }
}

public sealed class GetPanelProfileValidator : AbstractValidator<GetPanelProfileQuery>
{
    public GetPanelProfileValidator() => RuleFor(q => q.ManagerId).NotEmpty();
}

public sealed class UpdatePanelProfileValidator : AbstractValidator<UpdatePanelProfileCommand>
{
    public UpdatePanelProfileValidator()
    {
        RuleFor(q => q.ManagerId).NotEmpty();
        RuleFor(q => q.Input.Name).Must(name => name is null || name.Trim().Length is >= Restaurant.NameMinLength and <= Restaurant.NameMaxLength);
        RuleFor(q => q.Input.Address).Must(address => address is null || address.Trim().Length is >= Restaurant.AddressMinLength and <= Restaurant.AddressMaxLength);
        RuleFor(q => q.Input.Lat).Must((q, lat) => ListRestaurantsValidator.ValidLocation(lat, q.Input.Lng));
    }
}

public sealed class SetRestaurantOpenValidator : AbstractValidator<SetRestaurantOpenCommand>
{
    public SetRestaurantOpenValidator()
    {
        RuleFor(q => q.ManagerId).NotEmpty();
        RuleFor(q => q.Input.Open).NotNull();
    }
}

public sealed class GetRestaurantHoursValidator : AbstractValidator<GetRestaurantHoursQuery>
{
    public GetRestaurantHoursValidator() => RuleFor(q => q.ManagerId).NotEmpty();
}

public sealed class SetRestaurantHoursValidator : AbstractValidator<SetRestaurantHoursCommand>
{
    public SetRestaurantHoursValidator()
    {
        RuleFor(q => q.ManagerId).NotEmpty();
        RuleFor(q => q.Input).Must(days => days is { Length: 7 });
    }
}

public sealed class GetRestaurantSettingsValidator : AbstractValidator<GetRestaurantSettingsQuery>
{
    public GetRestaurantSettingsValidator() => RuleFor(q => q.ManagerId).NotEmpty();
}

public sealed class SetRestaurantSettingsValidator : AbstractValidator<SetRestaurantSettingsCommand>
{
    public SetRestaurantSettingsValidator()
    {
        RuleFor(q => q.ManagerId).NotEmpty();
        RuleFor(q => q.RemoteIpAddress).MaximumLength(64);
        RuleFor(q => q.Input.AllowCash).NotNull();
        RuleFor(q => q.Input.AllowExtras).NotNull();
        RuleFor(q => q.Input.EtaMin).NotNull();
        RuleFor(q => q.Input.EtaMax).NotNull();
        RuleFor(q => q.Input.DefaultCourier).Must(courier => courier is null or "dokoon" or "own")
            .WithMessage("defaultCourier must be dokoon or own.");
        RuleFor(q => q.Input.DeliveryProvider).Must(provider => provider is null or "DOKOON" or "RESTAURANT");
        RuleFor(q => q.Input.DefaultCourier).Must((command, courier) => courier is null || courier == command.Input.RequestedCourier)
            .WithMessage("The courier settings must agree.");
        RuleFor(q => q.Input.OwnCourierFee).NotNull().When(q => q.Input.DeliveryProvider == "RESTAURANT");
        RuleFor(q => q.Input.OwnCourierRadiusKm).NotNull().When(q => q.Input.DeliveryProvider == "RESTAURANT");
    }
}

public sealed class PanelHandlers(
    IManagedRestaurants restaurants, IUserDirectory users, CatalogLocationResolver locations, IOrderPolicyInfo orderPolicy,
    Dokoon.Modules.Onboarding.Contracts.IRestaurantPayoutInfo payouts,
    Dokoon.Modules.Onboarding.Contracts.IRestaurantTermsConfirmation terms, TimeProvider clock, IRestaurantDeliveryHistory deliveryHistory,
    IGlobalFinancePolicy finance)
    : IQueryHandler<GetPanelProfileQuery, Result<RestaurantProfileDto>>,
      ICommandHandler<AcceptPanelTermsCommand, Result<RestaurantProfileDto>>,
      ICommandHandler<UpdatePanelProfileCommand, Result<RestaurantProfileDto>>,
      ICommandHandler<SetRestaurantOpenCommand, Result<RestaurantOpenDto>>,
      IQueryHandler<GetRestaurantHoursQuery, Result<RestaurantHourDto[]>>,
      ICommandHandler<SetRestaurantHoursCommand, Result<RestaurantHourDto[]>>,
      IQueryHandler<GetRestaurantSettingsQuery, Result<RestaurantSettingsDto>>,
      ICommandHandler<SetRestaurantSettingsCommand, Result<RestaurantSettingsDto>>,
      ICommandHandler<SetRestaurantCourierAvailabilityCommand, Result<RestaurantSettingsDto>>
{
    public async ValueTask<Result<RestaurantProfileDto>> Handle(GetPanelProfileQuery query, CancellationToken cancellationToken)
    {
        var restaurant = await restaurants.FindAsync(query.ManagerId, cancellationToken);
        return restaurant is null ? CommonErrors.Forbidden : await ProfileAsync(restaurant, cancellationToken);
    }

    public async ValueTask<Result<RestaurantProfileDto>> Handle(AcceptPanelTermsCommand command, CancellationToken cancellationToken)
    {
        var restaurant = await restaurants.FindAsync(command.ManagerId, cancellationToken);
        if (restaurant is null)
        {
            return CommonErrors.Forbidden;
        }

        var accepted = await terms.AcceptAsync(command.ManagerId, command.Version, cancellationToken);
        return accepted.IsSuccess ? await ProfileAsync(restaurant, cancellationToken) : accepted.Error;
    }

    public async ValueTask<Result<RestaurantProfileDto>> Handle(UpdatePanelProfileCommand command, CancellationToken cancellationToken)
    {
        var restaurant = await restaurants.FindAsync(command.ManagerId, cancellationToken);
        if (restaurant is null)
        {
            return CommonErrors.Forbidden;
        }

        var input = command.Input;
        var location = await locations.ResolveAsync(input.Lat, input.Lng, null, cancellationToken);
        if (location.IsFailure)
        {
            return location.Error;
        }

        var updated = restaurant.UpdateProfile(input.Name ?? restaurant.Name, input.Address ?? restaurant.AddressText,
            location.Value.Point, location.Value.CityId);
        return updated.IsSuccess ? await ProfileAsync(restaurant, cancellationToken) : updated.Error;
    }

    public async ValueTask<Result<RestaurantOpenDto>> Handle(SetRestaurantOpenCommand command, CancellationToken cancellationToken)
    {
        var restaurant = await restaurants.FindAsync(command.ManagerId, cancellationToken);
        if (restaurant is null)
        {
            return CommonErrors.Forbidden;
        }

        restaurant.SetOpenSwitch(command.Input.Open!.Value);
        return new RestaurantOpenDto(restaurant.IsOpenSwitch);
    }

    public async ValueTask<Result<RestaurantHourDto[]>> Handle(GetRestaurantHoursQuery query, CancellationToken cancellationToken)
    {
        var restaurant = await restaurants.FindAsync(query.ManagerId, cancellationToken);
        return restaurant is null ? CommonErrors.Forbidden : Hours(restaurant.Schedule);
    }

    public async ValueTask<Result<RestaurantHourDto[]>> Handle(SetRestaurantHoursCommand command, CancellationToken cancellationToken)
    {
        var restaurant = await restaurants.FindAsync(command.ManagerId, cancellationToken);
        if (restaurant is null)
        {
            return CommonErrors.Forbidden;
        }

        var schedule = ParseHours(command.Input);
        if (schedule.IsFailure)
        {
            return schedule.Error;
        }

        restaurant.SetSchedule(schedule.Value);
        return Hours(restaurant.Schedule);
    }

    public async ValueTask<Result<RestaurantSettingsDto>> Handle(GetRestaurantSettingsQuery query, CancellationToken cancellationToken)
    {
        var restaurant = await restaurants.FindAsync(query.ManagerId, cancellationToken);
        return restaurant is null ? CommonErrors.Forbidden
            : Settings(restaurant, (await finance.ReadAsync(cancellationToken)).OwnCourierLimits);
    }

    public async ValueTask<Result<RestaurantSettingsDto>> Handle(SetRestaurantSettingsCommand command, CancellationToken cancellationToken)
    {
        var restaurant = await restaurants.FindAsync(command.ManagerId, cancellationToken);
        if (restaurant is null)
        {
            return CommonErrors.Forbidden;
        }

        var input = command.Input;
        var limits = (await finance.ReadAsync(cancellationToken)).OwnCourierLimits;
        if ((input.RequestedCourier ?? restaurant.DefaultCourier) == "own" && limits is not null
            && AboveLimits(limits, input.OwnCourierFee ?? restaurant.OwnCourierFee,
                input.OwnCourierRadiusKm ?? restaurant.OwnCourierRadiusKm) is { Count: > 0 } fields)
        {
            return CommonErrors.Validation(fields);
        }

        var before = RestaurantDeliveryValues.From(restaurant);
        var updated = restaurant.UpdateSettings(input.AllowCash!.Value, input.AllowExtras!.Value, input.EtaMin!.Value,
            input.EtaMax!.Value, input.RequestedCourier, input.FallbackToDokoon, input.OwnCourierFee, input.OwnCourierRadiusKm);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        var after = RestaurantDeliveryValues.From(restaurant);
        if (before != after)
        {
            var actor = new RestaurantDeliveryActor(command.ManagerId, restaurant.Name);
            deliveryHistory.Add(restaurant.Id, RestaurantDeliveryChange.Record(restaurant, before, after, actor, clock.GetUtcNow(),
                reason: null, command.RemoteIpAddress));
        }

        return Settings(restaurant, limits);
    }

    private async Task<RestaurantProfileDto> ProfileAsync(Restaurant restaurant, CancellationToken ct)
    {
        var phone = await users.PhoneOfAsync(restaurant.ManagerUserId, ct);
        var masked = phone is { Length: >= 8 } ? phone[..4] + "***" + phone[^4..] : string.Empty;
        var payout = await payouts.ForManagerAsync(restaurant.ManagerUserId, ct);
        var partnerTerms = await terms.GetAsync(restaurant.ManagerUserId, ct);
        return new RestaurantProfileDto(restaurant.Id, restaurant.Name, masked, restaurant.AddressText, restaurant.Lat, restaurant.Lng,
            restaurant.Rating, restaurant.ReviewCount, restaurant.IsOpenSwitch, restaurant.CommissionRateFor((await finance.ReadAsync(ct)).DefaultCommissionRate),
            payout?.ShebaMasked, payout?.PendingShebaChange ?? false, partnerTerms.Accepted, partnerTerms.Version);
    }

    public async ValueTask<Result<RestaurantSettingsDto>> Handle(SetRestaurantCourierAvailabilityCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var restaurant = await restaurants.FindAsync(command.ManagerId, cancellationToken);
        if (restaurant is null)
        {
            return CommonErrors.NotFound;
        }

        var now = clock.GetUtcNow();
        var updated = restaurant.SetOwnCourierAvailability(command.Input.Available!.Value, now);
        return updated.IsFailure ? updated.Error
            : Settings(restaurant, (await finance.ReadAsync(cancellationToken)).OwnCourierLimits, now);
    }

    private static Dictionary<string, string[]> AboveLimits(OwnCourierLimits limits, long? fee, double? radiusKm)
    {
        var fields = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (fee > limits.MaxFee)
        {
            fields["ownCourierFee"] = ["The fee is above the platform limit."];
        }

        if (radiusKm > limits.MaxRadiusKm)
        {
            fields["ownCourierRadiusKm"] = ["The radius is above the platform limit."];
        }

        return fields;
    }

    private RestaurantSettingsDto Settings(Restaurant restaurant, OwnCourierLimits? limits, DateTimeOffset? time = null)
    {
        var unavailableUntil = restaurant.OwnCourierUnavailableUntilAt(time ?? clock.GetUtcNow());
        var ownCourier = restaurant.DefaultCourier == "own";
        return new RestaurantSettingsDto(restaurant.AllowCash, restaurant.AllowExtras, restaurant.EtaMin, restaurant.EtaMax,
            orderPolicy.AcceptTimeoutSec, restaurant.DefaultCourier, ownCourier ? "RESTAURANT" : "DOKOON",
            restaurant.FallbackToDokoon, unavailableUntil is null, unavailableUntil,
            ownCourier ? restaurant.OwnCourierFee : null, ownCourier ? restaurant.OwnCourierRadiusKm : null, limits);
    }

    private static RestaurantHourDto[] Hours(WeeklySchedule schedule)
        => schedule.Days.Select(day => new RestaurantHourDto(day.Day, day.Open,
            day.From?.ToString("HH:mm", CultureInfo.InvariantCulture), day.To?.ToString("HH:mm", CultureInfo.InvariantCulture))).ToArray();

    private static Result<WeeklySchedule> ParseHours(RestaurantHourInput[] input)
    {
        var days = new DayHours[input.Length];
        for (var index = 0; index < input.Length; index++)
        {
            var day = input[index];
            if (day?.Day is not { } number || day.Open is not { } open
                || !TryTime(day.From, out var from) || !TryTime(day.To, out var to))
            {
                return CatalogErrors.HoursInvalid;
            }

            days[index] = new DayHours(number, open, from, to);
        }

        return WeeklySchedule.Create(days);
    }

    private static bool TryTime(string? input, out TimeOnly? time)
    {
        time = null;
        if (input is null)
        {
            return true;
        }

        if (!TimeOnly.TryParseExact(input, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return false;
        }

        time = parsed;
        return true;
    }
}

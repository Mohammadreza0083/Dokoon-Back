using System.Globalization;
using System.Text.RegularExpressions;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Geo.Domain.Cities;
using Dokoon.Modules.Geo.Domain.Zones;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.SharedKernel;
using Dokoon.SharedKernel.Text;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Geo.Application.Admin;

public sealed record CitySettingsCenter(double? Lat, double? Lng);
public sealed record CitySettingsRange(string? From, string? To);
public sealed record CitySettingsDay(int? Day, IReadOnlyList<CitySettingsRange?>? Ranges);
public sealed record CitySettingsHours(IReadOnlyList<CitySettingsDay?>? Days);

public sealed record AdminCitySettingsInput(string? Name, CitySettingsCenter? Center, double? RadiusKm, CitySettingsHours? Hours,
    string? SupportPhone, bool? Active, string? Reason, string? Password)
{
    public override string ToString() => nameof(AdminCitySettingsInput);
}

public sealed record AdminCityConfiguration(Guid Id, string Name, bool Active, CitySettingsCenter Center, double? RadiusKm,
    CitySettingsHours Hours, string? SupportPhone, int RestaurantCount, int CourierCount);
public sealed record AdminCityConfigurations(IReadOnlyList<AdminCityConfiguration> Items);

public interface IAdminCitySettingsStore
{
    Task<IReadOnlyList<City>> ListAsync(CancellationToken ct);
    Task<City?> FindForUpdateAsync(Guid id, CancellationToken ct);
    Task<bool> IsNameAvailableAsync(string name, Guid? excludeCityId, CancellationToken ct);
    Task ReplaceCoverageAsync(ServiceZone zone, CancellationToken ct);
    void Add(City city, ServiceZone zone);
}

public sealed record ListAdminCitySettingsQuery(Guid ActorUserId) : IQuery<Result<AdminCityConfigurations>>, IAdminRequest
{
    public string Permission => CityAdminPolicy.Manage;
}

public sealed record AuthorizeCitySettingsReplayQuery(Guid ActorUserId) : IQuery<Result<string>>, IAdminRequest
{
    public string Permission => CityAdminPolicy.Manage;
}

public sealed record CreateAdminCitySettingsCommand(Guid ActorUserId, AdminCitySettingsInput Input)
    : ICommand<Result<AdminCityConfiguration>>, IAdminRequest
{
    public string Permission => CityAdminPolicy.Manage;
}

public sealed record UpdateAdminCitySettingsCommand(Guid ActorUserId, Guid Id, AdminCitySettingsInput Input)
    : ICommand<Result<AdminCityConfiguration>>, IAdminRequest
{
    public string Permission => CityAdminPolicy.Manage;
}

public sealed class ListAdminCitySettingsQueryValidator : AbstractValidator<ListAdminCitySettingsQuery>
{
    public ListAdminCitySettingsQueryValidator() => RuleFor(query => query.ActorUserId).NotEmpty();
}

public sealed class AuthorizeCitySettingsReplayQueryValidator : AbstractValidator<AuthorizeCitySettingsReplayQuery>
{
    public AuthorizeCitySettingsReplayQueryValidator() => RuleFor(query => query.ActorUserId).NotEmpty();
}

public sealed class CreateAdminCitySettingsCommandValidator : AbstractValidator<CreateAdminCitySettingsCommand>
{
    public CreateAdminCitySettingsCommandValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Input).NotNull().SetValidator(new AdminCitySettingsInputValidator());
    }
}

public sealed class UpdateAdminCitySettingsCommandValidator : AbstractValidator<UpdateAdminCitySettingsCommand>
{
    public UpdateAdminCitySettingsCommandValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Input).NotNull().SetValidator(new AdminCitySettingsInputValidator());
        RuleFor(command => command.Input.Active).NotNull();
        RuleFor(command => command.Input.Hours).Must(hours => hours?.Days is { Count: > 0 })
            .When(command => command.Input.Active == true)
            .WithMessage("An active city needs at least one working day.");
    }
}

internal sealed partial class AdminCitySettingsInputValidator : AbstractValidator<AdminCitySettingsInput>
{
    public AdminCitySettingsInputValidator()
    {
        RuleFor(input => (input.Name ?? "").Trim()).Length(2, 40);
        RuleFor(input => input.Center).NotNull();
        RuleFor(input => input.Center!.Lat).NotNull().InclusiveBetween(24.5, 40.5).When(input => input.Center is not null);
        RuleFor(input => input.Center!.Lng).NotNull().InclusiveBetween(43.5, 63.5).When(input => input.Center is not null);
        RuleFor(input => input.RadiusKm).NotNull().InclusiveBetween(1d, 100d);
        RuleFor(input => input.Hours).Must(ValidHours).WithMessage("Working days must be distinct with one or two non-overlapping HH:mm ranges.");
        RuleFor(input => input.SupportPhone).MaximumLength(20).Must(phone => CanonicalPhone(phone) is not { } value || PhonePattern().IsMatch(value));
        RuleFor(input => (input.Reason ?? "").Trim()).Length(10, 500);
        RuleFor(input => input.Password).NotEmpty().MaximumLength(128);
    }

    public static string? CanonicalPhone(string? phone) => string.IsNullOrWhiteSpace(phone) ? null : PersianText.NormalizeDigits(phone.Trim());

    private static bool ValidHours(CitySettingsHours? hours)
    {
        if (hours?.Days is not { Count: <= 7 } days)
        {
            return false;
        }

        var seen = new HashSet<int>();
        foreach (var day in days)
        {
            if (day is null || day.Day is not (>= 0 and <= 6) || !seen.Add(day.Day.Value)
                || day.Ranges is not { Count: >= 1 and <= 2 } ranges || !ValidRanges(ranges))
            {
                return false;
            }
        }

        return true;
    }

    private static bool ValidRanges(IReadOnlyList<CitySettingsRange?> ranges)
    {
        var parsed = new List<(TimeOnly From, TimeOnly To)>(ranges.Count);
        foreach (var range in ranges)
        {
            if (range is null || !TimeOnly.TryParseExact(range.From, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from)
                || !TimeOnly.TryParseExact(range.To, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var to) || from >= to)
            {
                return false;
            }

            parsed.Add((from, to));
        }

        return parsed.Count == 1 || parsed[0].To <= parsed[1].From || parsed[1].To <= parsed[0].From;
    }

    [GeneratedRegex("\\A0[0-9]{2,10}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex PhonePattern();
}

public sealed class AdminCitySettingsHandler(IAdminCityScope scopes, IAdminRiskConfirmation risk, IAdminCitySettingsStore store,
    IRestaurantFinanceScope restaurants, ICityCourierRoster couriers, IAdminAuditLog audit, TimeProvider clock)
    : IQueryHandler<ListAdminCitySettingsQuery, Result<AdminCityConfigurations>>,
      IQueryHandler<AuthorizeCitySettingsReplayQuery, Result<string>>,
      ICommandHandler<CreateAdminCitySettingsCommand, Result<AdminCityConfiguration>>,
      ICommandHandler<UpdateAdminCitySettingsCommand, Result<AdminCityConfiguration>>
{
    private static readonly Error ForbiddenRole = new("FORBIDDEN_ROLE", "City settings are limited to global administrators.", ErrorKind.Forbidden);
    private static readonly Error CityExists = new("CITY_EXISTS", "A city with this name already exists.", ErrorKind.Conflict);

    public async ValueTask<Result<AdminCityConfigurations>> Handle(ListAdminCitySettingsQuery query, CancellationToken cancellationToken)
    {
        if (await scopes.GetAsync(query.ActorUserId, cancellationToken) is not { CityId: null })
        {
            return ForbiddenRole;
        }

        var cities = await store.ListAsync(cancellationToken);
        var items = new List<AdminCityConfiguration>(cities.Count);
        foreach (var city in cities)
        {
            items.Add(await MapAsync(city, cancellationToken));
        }

        return new AdminCityConfigurations(items);
    }

    public async ValueTask<Result<string>> Handle(AuthorizeCitySettingsReplayQuery query, CancellationToken cancellationToken)
        => await scopes.GetAsync(query.ActorUserId, cancellationToken) is { CityId: null } ? "global" : ForbiddenRole;

    public async ValueTask<Result<AdminCityConfiguration>> Handle(CreateAdminCitySettingsCommand command, CancellationToken cancellationToken)
    {
        var access = await AuthorizeAsync(command.ActorUserId, command.Input.Password!, cancellationToken);
        if (access.IsFailure)
        {
            return access.Error;
        }

        var name = command.Input.Name!.Trim();
        if (!await store.IsNameAvailableAsync(name, null, cancellationToken))
        {
            return CityExists;
        }

        var center = Center(command.Input);
        var city = City.Create(name, center, 0);
        Apply(city, command.Input, center, active: false);
        store.Add(city, ServiceZone.CreateCircle(city.Id, center, city.DeliveryRadiusKm!.Value));
        await audit.WriteCitySettingsAsync(command.ActorUserId, city.Id, new AdminCitySettingsAudit(null, Snapshot(city)), cancellationToken);
        return await MapAsync(city, cancellationToken);
    }

    public async ValueTask<Result<AdminCityConfiguration>> Handle(UpdateAdminCitySettingsCommand command, CancellationToken cancellationToken)
    {
        var access = await AuthorizeAsync(command.ActorUserId, command.Input.Password!, cancellationToken);
        if (access.IsFailure)
        {
            return access.Error;
        }

        var city = await store.FindForUpdateAsync(command.Id, cancellationToken);
        if (city is null)
        {
            return CommonErrors.NotFound;
        }

        if (!await store.IsNameAvailableAsync(command.Input.Name!.Trim(), command.Id, cancellationToken))
        {
            return CityExists;
        }

        var before = Snapshot(city);
        var center = Center(command.Input);
        var coverageChanged = city.DeliveryRadiusKm != command.Input.RadiusKm || city.Center.Y != center.Lat || city.Center.X != center.Lng;
        Apply(city, command.Input, center, command.Input.Active!.Value);
        if (coverageChanged)
        {
            await store.ReplaceCoverageAsync(ServiceZone.CreateCircle(city.Id, center, city.DeliveryRadiusKm!.Value), cancellationToken);
        }

        await audit.WriteCitySettingsAsync(command.ActorUserId, city.Id, new AdminCitySettingsAudit(before, Snapshot(city)), cancellationToken);
        return await MapAsync(city, cancellationToken);
    }

    private async Task<Result> AuthorizeAsync(Guid actor, string password, CancellationToken ct)
        => await scopes.GetAsync(actor, ct) is { CityId: null } ? await risk.VerifyAsync(actor, password, ct) : ForbiddenRole;

    private static GeoPoint Center(AdminCitySettingsInput input) => GeoPoint.Create(input.Center!.Lat!.Value, input.Center.Lng!.Value).Value;

    private static AdminCitySettingsAuditSnapshot Snapshot(City city)
    {
        var hours = city.OperatingHours is { } schedule
            ? string.Join('|', schedule.Days.Select(day => string.Create(CultureInfo.InvariantCulture,
                $"{day.Day}:{string.Join(',', day.Ranges.Select(range => $"{range.From}-{range.To}"))}"))) : null;
        return new AdminCitySettingsAuditSnapshot(city.Name, city.IsActive, city.Center.Y, city.Center.X, city.DeliveryRadiusKm,
            hours, city.SupportPhone is not null);
    }

    private static void Apply(City city, AdminCitySettingsInput input, GeoPoint center, bool active)
    {
        var days = input.Hours!.Days!.OrderBy(day => day!.Day).Select(day => new CityOperatingDay(day!.Day!.Value,
            day.Ranges!.OrderBy(range => range!.From, StringComparer.Ordinal)
                .Select(range => new CityOperatingRange(range!.From!, range.To!)).ToArray())).ToArray();
        city.ConfigureService(input.Name!, center, input.RadiusKm!.Value, new CityOperatingHours(days),
            AdminCitySettingsInputValidator.CanonicalPhone(input.SupportPhone), active);
    }

    private async Task<AdminCityConfiguration> MapAsync(City city, CancellationToken ct)
    {
        var restaurantCount = (await restaurants.CountsAsync(city.Id, clock.GetUtcNow(), ct)).Total;
        var courierCount = (await couriers.ApprovedUserIdsAsync(city.Id, ct)).Count;
        var days = city.OperatingHours?.Days.Select(day => new CitySettingsDay(day.Day,
            day.Ranges.Select(range => new CitySettingsRange(range.From, range.To)).ToArray())).ToArray() ?? [];
        return new AdminCityConfiguration(city.Id, city.Name, city.IsActive, new CitySettingsCenter(city.Center.Y, city.Center.X),
            city.DeliveryRadiusKm, new CitySettingsHours(days), city.SupportPhone, restaurantCount, courierCount);
    }
}

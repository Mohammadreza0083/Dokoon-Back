using System.Text.Json.Serialization;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Promotions.Domain.Campaigns;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Promotions.Application.Admin;

public sealed record BannerDestination(string Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Id = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Name = null);

public sealed record AdminBanner(Guid Id, string Title, string Kind, Guid CityId, string CityName, string ImageUrl,
    DateOnly StartDay, DateOnly EndDay, BannerDestination Destination, bool Enabled);

public sealed record AdminBannerList(IReadOnlyList<AdminBanner> Items);

public sealed record BannerInput(string? Title, string? Kind, Guid? CityId, Guid? ImageId, DateOnly? StartDay,
    DateOnly? EndDay, BannerDestination? Destination);

public sealed record ListAdminBanners(Guid ActorUserId, Guid? CityId) : IQuery<Result<AdminBannerList>>, IAdminRequest
{
    public string Permission => AdminBannerPermissions.Manage;
}

public sealed record ListAdminBannerDestinations(Guid ActorUserId, Guid? CityId) : IQuery<Result<BannerTargets>>, IAdminRequest
{
    public string Permission => AdminBannerPermissions.Manage;
}

public sealed record SaveAdminBanner(Guid ActorUserId, Guid? Id, BannerInput Input)
    : ICommand<Result<AdminBanner>>, IAdminRequest
{
    public string Permission => AdminBannerPermissions.Manage;
}

public sealed record SetAdminBannerStatus(Guid ActorUserId, Guid Id, bool? Enabled)
    : ICommand<Result<AdminBanner>>, IAdminRequest
{
    public string Permission => AdminBannerPermissions.Manage;
}

public sealed record CheckAdminBannerMutationScope(Guid ActorUserId, Guid? Id, Guid? CityId)
    : IQuery<Result<string>>, IAdminRequest
{
    public string Permission => AdminBannerPermissions.Manage;
}

public sealed class CheckAdminBannerMutationScopeValidator : AbstractValidator<CheckAdminBannerMutationScope>
{
    public CheckAdminBannerMutationScopeValidator()
    {
        RuleFor(request => request.ActorUserId).NotEmpty();
        RuleFor(request => request.Id).NotEqual(Guid.Empty);
        RuleFor(request => request.CityId).NotEqual(Guid.Empty);
    }
}

public sealed class ListAdminBannersValidator : AbstractValidator<ListAdminBanners>
{
    public ListAdminBannersValidator()
    {
        RuleFor(request => request.ActorUserId).NotEmpty();
        RuleFor(request => request.CityId).NotEqual(Guid.Empty);
    }
}

public sealed class ListAdminBannerDestinationsValidator : AbstractValidator<ListAdminBannerDestinations>
{
    public ListAdminBannerDestinationsValidator()
    {
        RuleFor(request => request.ActorUserId).NotEmpty();
        RuleFor(request => request.CityId).NotEqual(Guid.Empty);
    }
}

public sealed class SaveAdminBannerValidator : AbstractValidator<SaveAdminBanner>
{
    public SaveAdminBannerValidator()
    {
        RuleFor(request => request.ActorUserId).NotEmpty();
        RuleFor(request => request.Id).NotEqual(Guid.Empty);
        RuleFor(request => request.Input.Title).NotEmpty().MaximumLength(60).Must(title => title?.Trim().Length >= 2);
        RuleFor(request => request.Input.Kind).Must(kind => kind is "MAIN" or "PROMO");
        RuleFor(request => request.Input.CityId).NotNull().NotEqual(Guid.Empty);
        RuleFor(request => request.Input.ImageId).NotEqual(Guid.Empty).NotNull().When(request => request.Id is null);
        RuleFor(request => request.Input.ImageId).NotEqual(Guid.Empty);
        RuleFor(request => request.Input.StartDay).NotNull();
        RuleFor(request => request.Input.EndDay).NotNull().Must((request, end) => end >= request.Input.StartDay);
        RuleFor(request => request.Input.Destination).Must(destination => destination switch
        {
            { Kind: "rest" or "cat", Id: { Length: <= 64 } id } => Guid.TryParseExact(id, "D", out var target) && target != Guid.Empty,
            { Kind: "offers" or "none", Id: null } => true,
            _ => false,
        });
    }
}

public sealed class SetAdminBannerStatusValidator : AbstractValidator<SetAdminBannerStatus>
{
    public SetAdminBannerStatusValidator()
    {
        RuleFor(request => request.ActorUserId).NotEmpty();
        RuleFor(request => request.Id).NotEmpty();
        RuleFor(request => request.Enabled).NotNull();
    }
}

public interface IAdminBannerStore
{
    Task<IReadOnlyList<Banner>> ListAsync(Guid? cityId, CancellationToken ct);
    Task<bool> IsVisibleAsync(Guid id, Guid? cityId, CancellationToken ct);
    Task<Banner?> LockAsync(Guid id, Guid? cityId, CancellationToken ct);
    void Add(Banner banner);
}

public sealed class AdminBannerHandlers(IAdminCityScope scopes, IAdminBannerStore banners, IBannerTargetCatalog targets,
    IPublicCityNames cities, IBannerImagePublisher images, IAdminAuditLog audit, TimeProvider clock)
    : IQueryHandler<ListAdminBanners, Result<AdminBannerList>>,
        IQueryHandler<ListAdminBannerDestinations, Result<BannerTargets>>,
        IQueryHandler<CheckAdminBannerMutationScope, Result<string>>,
        ICommandHandler<SaveAdminBanner, Result<AdminBanner>>,
        ICommandHandler<SetAdminBannerStatus, Result<AdminBanner>>
{
    private static readonly TimeZoneInfo Tehran = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");
    private static readonly Error ForbiddenCity = new("FORBIDDEN_CITY", "The city is outside your scope.", ErrorKind.Forbidden);
    private static readonly Error InvalidBanner = new("VALIDATION", "The banner image, destination, city or day range is invalid.", ErrorKind.Validation);

    public async ValueTask<Result<string>> Handle(CheckAdminBannerMutationScope query, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        if (query.CityId is { } city && !scope.Allows(city))
        {
            return ForbiddenCity;
        }

        if (query.Id is { } id && !await banners.IsVisibleAsync(id, scope.CityId, cancellationToken))
        {
            return CommonErrors.NotFound;
        }

        return scope.CityId?.ToString("D") ?? "global";
    }

    public async ValueTask<Result<AdminBannerList>> Handle(ListAdminBanners request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        return scope is null ? CommonErrors.Forbidden
            : new AdminBannerList((await banners.ListAsync(scope.CityId ?? request.CityId, cancellationToken)).Select(ToDto).ToArray());
    }

    public async ValueTask<Result<BannerTargets>> Handle(ListAdminBannerDestinations request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        return scope is null ? CommonErrors.Forbidden : await targets.ListAsync(scope.CityId ?? request.CityId, cancellationToken);
    }

    public async ValueTask<Result<AdminBanner>> Handle(SaveAdminBanner request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var input = request.Input;
        var cityId = input.CityId!.Value;
        if (!scope.Allows(cityId))
        {
            return ForbiddenCity;
        }

        var now = clock.GetUtcNow();
        var cityName = await cities.GetNameAsync(cityId, cancellationToken);
        if (cityName is null || request.Id is null && input.StartDay!.Value < TehranDay(now))
        {
            return InvalidBanner;
        }

        var banner = request.Id is { } id ? await banners.LockAsync(id, scope.CityId, cancellationToken) : null;
        if (request.Id is not null && banner is null)
        {
            return CommonErrors.NotFound;
        }

        var destination = input.Destination!;
        var targetName = destination.Id is { } target
            ? await targets.NameAsync(cityId, destination.Kind, Guid.ParseExact(target, "D"), cancellationToken) : null;
        if (destination.Id is not null && targetName is null)
        {
            return InvalidBanner;
        }

        var image = input.ImageId is { } uploadId
            ? await images.PublishBannerAsync(uploadId, request.ActorUserId, cancellationToken) : null;
        var imageUrl = input.ImageId is null ? banner?.ImageUrl : image?.Large.AbsoluteUri;
        if (!Uri.TryCreate(imageUrl, UriKind.Absolute, out var validatedUrl) || validatedUrl.Scheme is not ("http" or "https"))
        {
            return InvalidBanner;
        }

        var details = new BannerDetails(input.Title!.Trim(), input.Kind!, cityId, cityName, validatedUrl.AbsoluteUri,
            input.StartDay!.Value, input.EndDay!.Value, destination.Kind, destination.Id, targetName);
        if (banner is null)
        {
            banner = Banner.Create(details, now);
            banners.Add(banner);
        }
        else
        {
            banner.Update(details);
        }

        await audit.WriteAsync(request.ActorUserId, request.Id is null ? "banner.created" : "banner.updated", banner.Id.ToString(),
            cancellationToken);
        return ToDto(banner);
    }

    public async ValueTask<Result<AdminBanner>> Handle(SetAdminBannerStatus request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var banner = await banners.LockAsync(request.Id, scope.CityId, cancellationToken);
        if (banner is null)
        {
            return CommonErrors.NotFound;
        }

        var changed = banner.SetEnabled(request.Enabled!.Value, TehranDay(clock.GetUtcNow()));
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        await audit.WriteAsync(request.ActorUserId, "banner.status.updated", banner.Id.ToString(), cancellationToken);
        return ToDto(banner);
    }

    private static DateOnly TehranDay(DateTimeOffset now)
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Tehran).DateTime);

    private static AdminBanner ToDto(Banner banner) => new(banner.Id, banner.Title, banner.Kind, banner.CityId, banner.CityName,
        banner.ImageUrl, banner.StartDay, banner.EndDay,
        new BannerDestination(banner.DestinationKind, banner.DestinationId, banner.DestinationName), banner.Enabled);
}

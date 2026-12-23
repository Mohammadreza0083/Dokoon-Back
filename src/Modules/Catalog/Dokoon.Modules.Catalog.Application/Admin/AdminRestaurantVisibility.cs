using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Catalog.Application.Admin;

public sealed record ArchiveAdminRestaurantCommand(Guid ActorUserId, Guid Id, string? Reason) : ICommand<Result>, IAdminRequest
{
    public string Permission => RestaurantAdminPolicy.Partners;
}

public sealed record ForceCloseAdminRestaurantCommand(Guid ActorUserId, Guid Id, DateTimeOffset? Until, string? Reason)
    : ICommand<Result>, IAdminRequest
{
    public string Permission => RestaurantAdminPolicy.Partners;
}

public sealed class ArchiveAdminRestaurantCommandValidator : AbstractValidator<ArchiveAdminRestaurantCommand>
{
    public ArchiveAdminRestaurantCommandValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Reason).Must(reason => reason?.Trim().Length is >= 10 and <= 500);
    }
}

public sealed class ForceCloseAdminRestaurantCommandValidator : AbstractValidator<ForceCloseAdminRestaurantCommand>
{
    public ForceCloseAdminRestaurantCommandValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Until).NotNull();
        RuleFor(command => command.Reason).Must(reason => reason?.Trim().Length is >= 10 and <= 500);
    }
}

public sealed class AdminRestaurantVisibilityHandler(IAdminCityScope scopes, IAdminRestaurants store, IAdminAuditLog audit, TimeProvider clock)
    : ICommandHandler<ArchiveAdminRestaurantCommand, Result>, ICommandHandler<ForceCloseAdminRestaurantCommand, Result>
{
    public async ValueTask<Result> Handle(ArchiveAdminRestaurantCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var scope = await scopes.GetAsync(command.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var restaurant = await store.FindAsync(command.Id, scope.CityId, track: true, cancellationToken);
        if (restaurant is null)
        {
            return CommonErrors.NotFound;
        }

        restaurant.Delete(clock.GetUtcNow());
        await audit.WriteAsync(command.ActorUserId, "restaurant.archived", command.Id.ToString(), cancellationToken);
        return Result.Success();
    }

    public async ValueTask<Result> Handle(ForceCloseAdminRestaurantCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var scope = await scopes.GetAsync(command.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var restaurant = await store.FindAsync(command.Id, scope.CityId, track: true, cancellationToken);
        if (restaurant is null)
        {
            return CommonErrors.NotFound;
        }

        var result = restaurant.ForceClose(command.Until!.Value, clock.GetUtcNow());
        if (result.IsSuccess)
        {
            await audit.WriteAsync(command.ActorUserId, "restaurant.force-closed", command.Id.ToString(), cancellationToken);
        }

        return result;
    }
}

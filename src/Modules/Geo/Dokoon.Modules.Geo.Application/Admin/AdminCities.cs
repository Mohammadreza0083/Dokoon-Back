using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Geo.Domain.Cities;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Geo.Application.Admin;

public static class CityAdminPolicy
{
    public const string Manage = "zones.manage";
}

public sealed record AdminCityDto(Guid Id, string Name, bool Active);
public sealed record AdminCityWriteDto(Guid Id, string Name, bool Enabled);
public sealed record AdminCityInput(string? Name, bool? Enabled);

public interface IAdminCities
{
    Task<IReadOnlyList<AdminCityDto>> ListAsync(Guid? cityId, CancellationToken ct);
    Task<City?> FindAsync(Guid id, Guid? cityId, CancellationToken ct);
}

public sealed record ListAdminCitiesQuery(Guid ActorUserId) : IQuery<Result<IReadOnlyList<AdminCityDto>>>, IAdminRequest
{
    public string? Permission => null;
}

public sealed record UpdateAdminCityCommand(Guid ActorUserId, Guid Id, AdminCityInput Input)
    : ICommand<Result<AdminCityWriteDto>>, IAdminRequest
{
    public string Permission => CityAdminPolicy.Manage;
}

public sealed class ListAdminCitiesQueryValidator : AbstractValidator<ListAdminCitiesQuery>
{
    public ListAdminCitiesQueryValidator() => RuleFor(query => query.ActorUserId).NotEmpty();
}

public sealed class UpdateAdminCityCommandValidator : AbstractValidator<UpdateAdminCityCommand>
{
    public UpdateAdminCityCommandValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Input.Name).NotEmpty().MaximumLength(City.MaxNameLength);
        RuleFor(command => command.Input.Enabled).NotNull();
    }
}

public sealed class AdminCitiesHandler(IAdminCityScope scopes, IAdminCities store)
    : IQueryHandler<ListAdminCitiesQuery, Result<IReadOnlyList<AdminCityDto>>>,
      ICommandHandler<UpdateAdminCityCommand, Result<AdminCityWriteDto>>
{
    public async ValueTask<Result<IReadOnlyList<AdminCityDto>>> Handle(ListAdminCitiesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var scope = await scopes.GetAsync(query.ActorUserId, cancellationToken);
        return scope is null ? CommonErrors.Forbidden
            : Result<IReadOnlyList<AdminCityDto>>.Success(await store.ListAsync(scope.CityId, cancellationToken));
    }

    public async ValueTask<Result<AdminCityWriteDto>> Handle(UpdateAdminCityCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var scope = await scopes.GetAsync(command.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var city = await store.FindAsync(command.Id, scope.CityId, cancellationToken);
        if (city is null)
        {
            return CommonErrors.NotFound;
        }

        city.Rename(command.Input.Name!);
        if (command.Input.Enabled == true) city.Activate();
        else city.Deactivate();
        return new AdminCityWriteDto(city.Id, city.Name, city.IsActive);
    }
}

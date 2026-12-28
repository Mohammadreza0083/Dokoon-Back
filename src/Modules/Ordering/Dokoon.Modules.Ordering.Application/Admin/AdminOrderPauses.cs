using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.Admin;

public sealed record CityOrderPause(bool Paused, string Message, DateTimeOffset? Since)
{
    public static readonly CityOrderPause Default = new(false, string.Empty, null);
}

public sealed record CityOrderPauseDto(Guid CityId, string CityName, bool Paused, string Message, DateTimeOffset? Since);
public sealed record CityOrderPauseList(IReadOnlyList<CityOrderPauseDto> Items);

public interface IAdminOrderPauses
{
    Task<IReadOnlyDictionary<Guid, CityOrderPause>> ReadAsync(IReadOnlyCollection<Guid> cityIds, CancellationToken ct);
    Task<Result<CityOrderPause>> ChangeAsync(CityOrderPauseChange change, CancellationToken ct);
}

public sealed record CityOrderPauseChange(Guid CityId, Guid ActorUserId, Guid RequestKey, bool Paused, string Message,
    DateTimeOffset At, string Reason, string? IpAddress);

public sealed record ListAdminOrderPauses(Guid ActorUserId) : IQuery<Result<CityOrderPauseList>>, IAdminRequest
{
    public string Permission => AdminOrderPermissions.Read;
}

public sealed record AdminOrderPauseInput(bool? Paused, string? Message, string? Reason, string? Password)
{
    public override string ToString() => nameof(AdminOrderPauseInput);
}

public sealed record SaveAdminOrderPause(Guid ActorUserId, Guid CityId, Guid RequestKey, AdminOrderPauseInput Input, string? RemoteIpAddress)
    : ICommand<Result<CityOrderPauseDto>>, IAdminRequest
{
    public string Permission => AdminOrderPermissions.Manage;
}

public sealed class ListAdminOrderPausesValidator : AbstractValidator<ListAdminOrderPauses>
{
    public ListAdminOrderPausesValidator() => RuleFor(query => query.ActorUserId).NotEmpty();
}

public sealed class SaveAdminOrderPauseValidator : AbstractValidator<SaveAdminOrderPause>
{
    public SaveAdminOrderPauseValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.CityId).NotEmpty();
        RuleFor(command => command.RequestKey).NotEmpty();
        RuleFor(command => command.Input.Paused).NotNull();
        RuleFor(command => command.Input.Message).NotNull().MaximumLength(200);
        RuleFor(command => (command.Input.Message ?? string.Empty).Trim()).MinimumLength(5)
            .When(command => command.Input.Paused == true);
        RuleFor(command => (command.Input.Reason ?? string.Empty).Trim()).Length(10, 500);
        RuleFor(command => command.Input.Password).NotEmpty().MaximumLength(128);
        RuleFor(command => command.RemoteIpAddress).MaximumLength(64);
    }
}

public sealed class AdminOrderPauseHandler(IAdminCityScope scopes, ICitySummaryDirectory cities, IAdminOrderPauses pauses,
    IAdminRiskConfirmation confirmation, TimeProvider clock)
    : IQueryHandler<ListAdminOrderPauses, Result<CityOrderPauseList>>,
      ICommandHandler<SaveAdminOrderPause, Result<CityOrderPauseDto>>
{
    private static readonly Error ForbiddenRole = new("FORBIDDEN_ROLE",
        "Only a global administrator can change a city order pause.", ErrorKind.Forbidden);

    public async ValueTask<Result<CityOrderPauseList>> Handle(ListAdminOrderPauses query, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null) return CommonErrors.Forbidden;

        var directory = await cities.ListAsync(scope.CityId, cancellationToken);
        var states = await pauses.ReadAsync(directory.Select(city => city.Id).ToArray(), cancellationToken);
        return new CityOrderPauseList(directory.Select(city => Map(city, states.GetValueOrDefault(city.Id, CityOrderPause.Default))).ToArray());
    }

    public async ValueTask<Result<CityOrderPauseDto>> Handle(SaveAdminOrderPause command, CancellationToken cancellationToken)
    {
        var authorized = await CheckWriteRoleAsync(command.ActorUserId, cancellationToken);
        if (authorized.IsFailure) return authorized.Error;

        var verified = await confirmation.VerifyAsync(command.ActorUserId, command.Input.Password!, cancellationToken);
        if (verified.IsFailure) return verified.Error;
        var city = (await cities.ListAsync(command.CityId, cancellationToken)).SingleOrDefault();
        if (city is null) return CommonErrors.NotFound;

        var at = DateTimeOffset.FromUnixTimeMilliseconds(clock.GetUtcNow().ToUnixTimeMilliseconds());
        var change = new CityOrderPauseChange(city.Id, command.ActorUserId, command.RequestKey, command.Input.Paused!.Value,
            command.Input.Message!.Trim(), at, command.Input.Reason!.Trim(), command.RemoteIpAddress);
        var saved = await pauses.ChangeAsync(change, cancellationToken);
        return saved.IsSuccess ? Map(city, saved.Value) : saved.Error;
    }

    private async Task<Result> CheckWriteRoleAsync(Guid actorUserId, CancellationToken ct)
        => await scopes.GetAsync(actorUserId, ct) switch
        {
            null => CommonErrors.Forbidden,
            { CityId: not null } => ForbiddenRole,
            _ => Result.Success(),
        };

    private static CityOrderPauseDto Map(CitySummary city, CityOrderPause pause)
        => new(city.Id, city.Name, pause.Paused, pause.Message, pause.Since);
}

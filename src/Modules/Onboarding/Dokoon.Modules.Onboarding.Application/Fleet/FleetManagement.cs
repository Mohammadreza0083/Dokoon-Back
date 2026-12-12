using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Onboarding.Application.Abstractions;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Onboarding.Application.Fleets;

public sealed record FleetCountsDto(int Total, int Active);

public sealed record FleetDto(Guid Id, string Name, string Type, string Status, FleetCountsDto Drivers);

public sealed record FleetDriverDto(Guid Id, string Name, string PhoneMasked, string VehicleType, bool Active, DateTimeOffset AddedAt);

public sealed record AddFleetDriverInput(string? Name, string? Phone, string? VehicleType);

/// <summary>At least one field; the draft rejects an empty patch with 422.</summary>
public sealed record UpdateFleetDriverInput(bool? Active, string? Name);

public sealed record GetFleetQuery(Guid ManagerId) : IQuery<Result<FleetDto>>;

public sealed record ListFleetDriversQuery(Guid ManagerId, string? Cursor, int Limit, bool? Active)
    : IQuery<Result<CursorPage<FleetDriverDto>>>;

public sealed record AddFleetDriverCommand(Guid ManagerId, AddFleetDriverInput Input) : ICommand<Result<FleetDriverDto>>;

public sealed record UpdateFleetDriverCommand(Guid ManagerId, Guid DriverId, UpdateFleetDriverInput Input) : ICommand<Result<FleetDriverDto>>;

public sealed class GetFleetValidator : AbstractValidator<GetFleetQuery>
{
    public GetFleetValidator() => RuleFor(x => x.ManagerId).NotEmpty();
}

public sealed class ListFleetDriversValidator : AbstractValidator<ListFleetDriversQuery>
{
    public ListFleetDriversValidator()
    {
        RuleFor(x => x.ManagerId).NotEmpty();
        RuleFor(x => x.Limit).InclusiveBetween(1, PageRequestValidator.MaxLimit);
        RuleFor(x => x.Cursor).Must(cursor => CursorCodec.TryDecode(cursor, out _)).When(x => x.Cursor is not null)
            .WithMessage("The cursor is not valid.");
    }
}

public sealed class AddFleetDriverValidator : AbstractValidator<AddFleetDriverCommand>
{
    public AddFleetDriverValidator()
    {
        RuleFor(x => x.ManagerId).NotEmpty();
        RuleFor(x => x.Input.Name).Must(name => name?.Trim().Length is >= Courier.NameMinLength and <= Courier.NameMaxLength);
        RuleFor(x => x.Input.Phone).NotEmpty();
        RuleFor(x => x.Input.VehicleType).Must(value => value is null or "car" or "motorcycle");
    }
}

public sealed class UpdateFleetDriverValidator : AbstractValidator<UpdateFleetDriverCommand>
{
    public UpdateFleetDriverValidator()
    {
        RuleFor(x => x.ManagerId).NotEmpty();
        RuleFor(x => x.DriverId).NotEmpty();
        RuleFor(x => x.Input).Must(input => input.Active is not null || input.Name is not null)
            .WithMessage("Send active, name or both.");
        RuleFor(x => x.Input.Name).Must(name => name is null || name.Trim().Length is >= Courier.NameMinLength and <= Courier.NameMaxLength);
    }
}

/// <summary>
/// B-30 fleet panel: the fleet always comes from the signed-in manager, never from the client.
/// Reads work on a suspended fleet; writes answer FLEET_SUSPENDED.
/// </summary>
public sealed class FleetPanelHandler(
    IFleets fleets,
    ICouriers couriers,
    IUserDirectory users,
    IUserProvisioning provisioning,
    TimeProvider clock)
    : IQueryHandler<GetFleetQuery, Result<FleetDto>>,
      IQueryHandler<ListFleetDriversQuery, Result<CursorPage<FleetDriverDto>>>,
      ICommandHandler<AddFleetDriverCommand, Result<FleetDriverDto>>,
      ICommandHandler<UpdateFleetDriverCommand, Result<FleetDriverDto>>
{
    public async ValueTask<Result<FleetDto>> Handle(GetFleetQuery query, CancellationToken cancellationToken)
    {
        var fleet = await fleets.FindByManagerAsync(query.ManagerId, cancellationToken);
        if (fleet is null)
        {
            return OnboardingErrors.NotFleetManager;
        }

        return new FleetDto(fleet.Id, fleet.Name, TypeName(fleet.Type), StatusName(fleet.Status),
            new FleetCountsDto(
                await couriers.CountForFleetAsync(fleet.Id, cancellationToken),
                await couriers.CountActiveForFleetAsync(fleet.Id, cancellationToken)));
    }

    public async ValueTask<Result<CursorPage<FleetDriverDto>>> Handle(ListFleetDriversQuery query, CancellationToken cancellationToken)
    {
        var fleet = await fleets.FindByManagerAsync(query.ManagerId, cancellationToken);
        if (fleet is null)
        {
            return OnboardingErrors.NotFleetManager;
        }

        var after = CursorCodec.TryDecode(query.Cursor, out var position) ? position : (CursorPosition?)null;
        var rows = await couriers.ListForFleetAsync(fleet.Id, after, query.Active, query.Limit, cancellationToken);
        var items = new List<FleetDriverDto>();
        foreach (var row in rows.Take(query.Limit))
        {
            items.Add(await DriverAsync(row, cancellationToken));
        }

        var next = rows.Count > query.Limit ? CursorCodec.Encode(new CursorPosition(rows[query.Limit - 1].CreatedAt, rows[query.Limit - 1].Id)) : null;
        return new CursorPage<FleetDriverDto>(items, next);
    }

    public async ValueTask<Result<FleetDriverDto>> Handle(AddFleetDriverCommand command, CancellationToken cancellationToken)
    {
        var fleet = await fleets.FindByManagerAsync(command.ManagerId, cancellationToken);
        if (fleet is null)
        {
            return OnboardingErrors.NotFleetManager;
        }

        // Refuse before provisioning: a suspended or full fleet must not create Identity users.
        if (fleet.Status != FleetStatus.Active)
        {
            return OnboardingErrors.FleetSuspended;
        }

        if (await couriers.CountForFleetAsync(fleet.Id, cancellationToken) >= Fleet.MaxDrivers)
        {
            return OnboardingErrors.FleetDriverLimit;
        }

        var phone = PhoneNumber.Create(command.Input.Phone);
        if (phone.IsFailure)
        {
            return phone.Error.AtField("phone");
        }

        var vehicle = command.Input.VehicleType switch
        {
            "car" => VehicleType.Car,
            _ => VehicleType.Motorcycle,
        };

        var user = await provisioning.EnsureUserAsync(phone.Value, cancellationToken);
        if (user.IsFailure)
        {
            return user.Error;
        }

        var existing = await couriers.FindAsync(user.Value, cancellationToken);
        // Re-read after provisioning: the pre-check above closed the door before the user was made,
        // this one keeps the count honest if another manager added a driver in between.
        var count = await couriers.CountForFleetAsync(fleet.Id, cancellationToken);
        var driver = fleet.AddDriver(user.Value, command.Input.Name!, vehicle, existing, count, clock.GetUtcNow());
        if (driver.IsFailure)
        {
            return driver.Error;
        }

        if (existing is null)
        {
            couriers.Add(driver.Value);
        }

        return await DriverAsync(driver.Value, cancellationToken);
    }

    public async ValueTask<Result<FleetDriverDto>> Handle(UpdateFleetDriverCommand command, CancellationToken cancellationToken)
    {
        var fleet = await fleets.FindByManagerAsync(command.ManagerId, cancellationToken);
        if (fleet is null)
        {
            return OnboardingErrors.NotFleetManager;
        }

        if (fleet.Status != FleetStatus.Active)
        {
            return OnboardingErrors.FleetSuspended;
        }

        var driver = await couriers.FindByIdAsync(command.DriverId, cancellationToken);
        // Another fleet's driver is a 404, not a 403: its existence must not leak.
        if (driver is null || driver.FleetId != fleet.Id)
        {
            return CommonErrors.NotFound;
        }

        if (command.Input.Active is false)
        {
            driver.DeactivateInFleet(clock.GetUtcNow());
        }
        else if (command.Input.Active is true)
        {
            driver.ReactivateInFleet();
        }

        if (command.Input.Name is { } name)
        {
            var renamed = driver.Rename(name);
            if (renamed.IsFailure)
            {
                return renamed.Error;
            }
        }

        return await DriverAsync(driver, cancellationToken);
    }

    private async Task<FleetDriverDto> DriverAsync(Courier courier, CancellationToken ct)
    {
        var phone = await users.PhoneOfAsync(courier.UserId, ct);
        var masked = PhoneNumber.Create(phone) is { IsSuccess: true } parsed ? parsed.Value.ToString() : string.Empty;
        return new FleetDriverDto(courier.Id, courier.Name, masked,
            courier.VehicleType == VehicleType.Car ? "car" : "motorcycle", courier.IsActiveInFleet, courier.CreatedAt);
    }

    private static string TypeName(FleetType type) => type == FleetType.Taxi ? "taxi" : "motor_team";

    private static string StatusName(FleetStatus status) => status == FleetStatus.Active ? "active" : "suspended";
}

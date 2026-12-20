using System.Text.Json.Serialization;
using Dokoon.Modules.Content.Contracts;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Onboarding.Application.Abstractions;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Onboarding.Application.Couriers;

/// <summary>Courier contract: /c/registration (vehicleType is a planned optional field).</summary>
public sealed record CourierRegistrationInput(string? Name, string? NationalId, string? Plate, string? Sheba, string? VehicleType, Guid? CityId = null);

public sealed record CourierMeDocumentDto(Guid Type, string Status,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? ExpiresAt);

public sealed record CourierMeDto(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Name,
    string Phone,
    string Status,
    IReadOnlyList<CourierMeDocumentDto> Docs);

public sealed record CourierDocTypeDto(
    Guid Id,
    string Label,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Sub,
    bool Required);

public sealed record RegisterCourierCommand(Guid UserId, CourierRegistrationInput Input) : ICommand<Result>;

/// <summary>The endpoint only hands over the stream and the declared length; the file never becomes an IFormFile here.</summary>
public sealed record UploadCourierDocumentCommand(Guid UserId, Guid DocTypeId, Stream Content, long DeclaredLength) : ICommand<Result<Guid>>;

public sealed record GetCourierMeQuery(Guid UserId) : IQuery<Result<CourierMeDto>>;

public sealed record GetCourierDocTypesQuery(Guid UserId) : IQuery<Result<IReadOnlyList<CourierDocTypeDto>>>;

public sealed class RegisterCourierValidator : AbstractValidator<RegisterCourierCommand>
{
    public RegisterCourierValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Input.Name).Must(name => name?.Trim().Length is >= Courier.NameMinLength and <= Courier.NameMaxLength);
        RuleFor(x => x.Input.NationalId).NotEmpty();
        RuleFor(x => x.Input.Plate).NotEmpty();
        RuleFor(x => x.Input.Sheba).NotEmpty();
        RuleFor(x => x.Input.CityId).NotEqual(Guid.Empty);
        RuleFor(x => x.Input.VehicleType).Must(value => value is null or "motorcycle" or "car");
    }
}

public sealed class UploadCourierDocumentValidator : AbstractValidator<UploadCourierDocumentCommand>
{
    public UploadCourierDocumentValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.DocTypeId).NotEmpty();
        RuleFor(x => x.Content).NotNull();
        RuleFor(x => x.DeclaredLength).GreaterThanOrEqualTo(0);
    }
}

public sealed class GetCourierMeValidator : AbstractValidator<GetCourierMeQuery>
{
    public GetCourierMeValidator() => RuleFor(x => x.UserId).NotEmpty();
}

public sealed class GetCourierDocTypesValidator : AbstractValidator<GetCourierDocTypesQuery>
{
    public GetCourierDocTypesValidator() => RuleFor(x => x.UserId).NotEmpty();
}

/// <summary>
/// B-29: independent courier registration, document ingest through Media and the courier profile.
/// The session supplies the user; no identifier of the owner ever comes from the body.
/// </summary>
public sealed class CourierHandler(
    ICouriers couriers,
    IPartnerDocuments documents,
    IPartnerDocTypes docTypes,
    IPrivateImageIngest ingest,
    IUserDirectory users,
    IFleets fleets,
    ICityDirectory cities,
    TimeProvider clock)
    : ICommandHandler<RegisterCourierCommand, Result>,
      ICommandHandler<UploadCourierDocumentCommand, Result<Guid>>,
      IQueryHandler<GetCourierMeQuery, Result<CourierMeDto>>,
      IQueryHandler<GetCourierDocTypesQuery, Result<IReadOnlyList<CourierDocTypeDto>>>
{
    public async ValueTask<Result> Handle(RegisterCourierCommand command, CancellationToken cancellationToken)
    {
        var input = command.Input;
        var nationalId = NationalId.Create(input.NationalId);
        if (nationalId.IsFailure)
        {
            return nationalId.Error.AtField("nationalId");
        }

        var sheba = Sheba.Create(input.Sheba);
        if (sheba.IsFailure)
        {
            return sheba.Error.AtField("sheba");
        }

        var vehicle = input.VehicleType switch
        {
            null or "motorcycle" => VehicleType.Motorcycle,
            "car" => VehicleType.Car,
            _ => (VehicleType?)null,
        };
        if (vehicle is null)
        {
            return CommonErrors.Validation(new Dictionary<string, string[]> { ["vehicleType"] = ["Use motorcycle or car."] });
        }

        var existing = await couriers.FindAsync(command.UserId, cancellationToken);
        if (existing is not null && (existing.FleetId is not null || existing.Status != CourierStatus.Rejected))
        {
            return OnboardingErrors.AlreadyRegistered;
        }

        if (input.CityId is { } city && !await cities.IsActiveAsync(city, cancellationToken))
        {
            return CommonErrors.Validation(new Dictionary<string, string[]> { ["cityId"] = ["The city is not active."] });
        }

        var registration = new IndependentCourierRegistration(input.Name!, nationalId.Value, input.Plate!, vehicle.Value, sheba.Value);
        if (existing is null)
        {
            var registered = Courier.RegisterIndependent(command.UserId, registration, clock.GetUtcNow());
            if (registered.IsFailure)
            {
                return registered.Error;
            }

            if (input.CityId is { } cityId)
            {
                registered.Value.AssignCity(cityId);
            }

            couriers.Add(registered.Value);
        }
        else
        {
            var reregistered = existing.Reregister(registration, clock.GetUtcNow());
            if (reregistered.IsFailure)
            {
                return reregistered.Error;
            }

            if (input.CityId is { } cityId)
            {
                existing.AssignCity(cityId);
            }
        }

        return Result.Success();
    }

    public async ValueTask<Result<Guid>> Handle(UploadCourierDocumentCommand command, CancellationToken cancellationToken)
    {
        var courier = await couriers.FindAsync(command.UserId, cancellationToken);
        if (courier is null)
        {
            return OnboardingErrors.NotRegistered;
        }

        if (courier.FleetId is not null)
        {
            return OnboardingErrors.FleetDriverNoDocuments;
        }

        var types = await docTypes.ActiveAsync(PartnerKind.Courier, cancellationToken);
        if (!types.Any(type => type.Id == command.DocTypeId))
        {
            return OnboardingErrors.DocTypeUnknown;
        }

        var upload = await ingest.IngestAsync(command.Content, command.DeclaredLength, command.UserId, cancellationToken);
        if (upload.IsFailure)
        {
            return upload.Error;
        }

        var now = clock.GetUtcNow();
        var document = await documents.FindAsync(command.UserId, DocumentOwner.Courier, command.DocTypeId, cancellationToken);
        if (document is null)
        {
            documents.Add(PartnerDocument.Submit(command.UserId, DocumentOwner.Courier, command.DocTypeId, upload.Value, now));
        }
        else
        {
            document.Resubmit(upload.Value, now);
        }

        return upload.Value;
    }

    public async ValueTask<Result<CourierMeDto>> Handle(GetCourierMeQuery query, CancellationToken cancellationToken)
    {
        var phone = await users.PhoneOfAsync(query.UserId, cancellationToken) ?? string.Empty;
        var courier = await couriers.FindAsync(query.UserId, cancellationToken);
        if (courier is null)
        {
            return new CourierMeDto(null, phone, "new", []);
        }

        var status = courier.FleetId is { } fleetId
            ? (courier.IsActiveInFleet && await fleets.FindAsync(fleetId, cancellationToken) is { Status: FleetStatus.Active }
                ? "approved"
                : "suspended")
            : courier.Status switch
            {
                CourierStatus.Pending => "pending",
                CourierStatus.Approved => "approved",
                CourierStatus.Rejected => "rejected",
                _ => "suspended",
            };

        if (courier.FleetId is not null)
        {
            return new CourierMeDto(courier.Name, phone, status, []);
        }

        var types = await docTypes.ActiveAsync(PartnerKind.Courier, cancellationToken);
        var rows = (await documents.ListAsync(query.UserId, DocumentOwner.Courier, cancellationToken)).ToDictionary(row => row.DocTypeId);
        var docs = types.Select(type =>
        {
            var row = rows.GetValueOrDefault(type.Id);
            var state = row?.Status switch
            {
                PartnerDocumentStatus.Approved => "ok",
                PartnerDocumentStatus.Waiting => "wait",
                _ => "bad",
            };
            var expiresAt = row is { Status: PartnerDocumentStatus.Approved } ? row.ExpiresAt : null;
            return new CourierMeDocumentDto(type.Id, state, expiresAt);
        }).ToList();
        return new CourierMeDto(courier.Name, phone, status, docs);
    }

    public async ValueTask<Result<IReadOnlyList<CourierDocTypeDto>>> Handle(GetCourierDocTypesQuery query, CancellationToken cancellationToken)
    {
        var courier = await couriers.FindAsync(query.UserId, cancellationToken);
        if (courier?.FleetId is not null)
        {
            // The fleet manager is responsible for its drivers' documents; we ask them for nothing.
            return Result<IReadOnlyList<CourierDocTypeDto>>.Success([]);
        }

        var types = await docTypes.ActiveAsync(PartnerKind.Courier, cancellationToken);
        IReadOnlyList<CourierDocTypeDto> answer = types.Select(type => new CourierDocTypeDto(type.Id, type.Label, type.Hint, type.Required)).ToList();
        return Result<IReadOnlyList<CourierDocTypeDto>>.Success(answer);
    }
}

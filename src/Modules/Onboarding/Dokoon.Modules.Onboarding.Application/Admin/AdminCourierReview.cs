using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Content.Contracts;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Onboarding.Application.Admin;

public sealed record CourierReviewInput(bool? Approved, Guid? CityId, string? Reason);
public sealed record CourierDocumentReviewInput(bool? Approved, DateOnly? ExpiresAt, string? Reason);
public sealed record AdminFleetInput(Guid CityId, string? Name, string? Type, string? ManagerPhone, string? Password, string? Reason)
{
    public override string ToString() => nameof(AdminFleetInput);
}
public sealed record AdminFleetDto(Guid Id, string Name, string Type, Guid CityId, Guid ManagerId, bool Active, decimal? CommissionRate = null)
{
    public static AdminFleetDto From(Fleet fleet) => new(fleet.Id, fleet.Name,
        fleet.Type == FleetType.Taxi ? "taxi" : "motor_team", fleet.CityId!.Value,
        fleet.ManagerUserId, fleet.Status == FleetStatus.Active, fleet.CommissionRate);
}
public sealed record ReviewIndependentCourier(Guid ActorUserId, Guid Id, CourierReviewInput Input) : ICommand<Result>, IAdminRequest
{
    public string Permission => AdminCourierPermissions.Review;
}
public sealed record ReviewCourierDocument(Guid ActorUserId, Guid Id, Guid DocumentId, CourierDocumentReviewInput Input)
    : ICommand<Result>, IAdminRequest
{
    public string Permission => AdminCourierPermissions.Review;
}
public sealed record CreateAdminFleet(Guid ActorUserId, AdminFleetInput Input) : ICommand<Result<AdminFleetDto>>, IAdminRequest
{
    public string Permission => AdminCourierPermissions.ManageFleets;
}

public sealed class ReviewIndependentCourierValidator : AbstractValidator<ReviewIndependentCourier>
{
    public ReviewIndependentCourierValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.Input.Approved).NotNull();
        RuleFor(x => x.Input.CityId).NotEmpty().When(x => x.Input.Approved == true);
        RuleFor(x => (x.Input.Reason ?? string.Empty).Trim()).NotEmpty().MaximumLength(Domain.Courier.RejectReasonMaxLength)
            .When(x => x.Input.Approved == false);
    }
}
public sealed class ReviewCourierDocumentValidator : AbstractValidator<ReviewCourierDocument>
{
    public ReviewCourierDocumentValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.DocumentId).NotEmpty();
        RuleFor(x => x.Input.Approved).NotNull();
        RuleFor(x => (x.Input.Reason ?? string.Empty).Trim()).NotEmpty().MaximumLength(PartnerDocument.RejectReasonMaxLength)
            .When(x => x.Input.Approved == false);
    }
}
public sealed class CreateAdminFleetValidator : AbstractValidator<CreateAdminFleet>
{
    public CreateAdminFleetValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.Input.CityId).NotEmpty();
        RuleFor(x => (x.Input.Name ?? string.Empty).Trim()).NotEmpty().Length(Fleet.NameMinLength, Fleet.NameMaxLength);
        RuleFor(x => x.Input.Type).Must(value => value is "taxi" or "motor_team");
        RuleFor(x => x.Input.ManagerPhone).NotEmpty().MaximumLength(32);
        RuleFor(x => x.Input.Password).NotEmpty().MaximumLength(256);
        RuleFor(x => (x.Input.Reason ?? string.Empty).Trim()).Length(10, 500);
    }
}

public sealed class AdminCourierReviewHandler(IAdminCityScope scopes, IAdminCourierReviewStore reviews,
    IAdminCourierStore couriers, IndependentCourierReviewer reviewer, IUserProvisioning users, ICityDirectory cities,
    IAdminRiskConfirmation confirmation, IAdminAuditLog audit, TimeProvider clock)
    : ICommandHandler<ReviewIndependentCourier, Result>, ICommandHandler<ReviewCourierDocument, Result>,
      ICommandHandler<CreateAdminFleet, Result<AdminFleetDto>>
{
    private static readonly Error UnknownCity = new("CITY_UNKNOWN", "The city is not active.", ErrorKind.Validation);
    private static readonly Error ExistingFleet = new("FLEET_MANAGER_EXISTS",
        "This account already manages a fleet.", ErrorKind.Conflict);

    public async ValueTask<Result> Handle(ReviewIndependentCourier request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is null || (request.Input.CityId is { } destination && !scope.Allows(destination)))
        {
            return CommonErrors.Forbidden;
        }

        var courier = await reviews.PendingAsync(request.Id, scope.CityId, cancellationToken);
        if (courier is null)
        {
            return CommonErrors.NotFound;
        }

        return await reviewer.DecideAsync(courier, request.ActorUserId, request.Input, cancellationToken);
    }

    public async ValueTask<Result> Handle(ReviewCourierDocument request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var courier = await reviews.PendingAsync(request.Id, scope.CityId, cancellationToken);
        var active = courier is null ? await couriers.GetAsync(request.Id, scope.CityId, tracked: false, cancellationToken) : null;
        var owner = courier ?? active?.Courier;
        if (owner is null || !owner.IsIndependent)
        {
            return CommonErrors.NotFound;
        }

        var document = await reviews.DocumentAsync(owner.UserId, request.DocumentId, cancellationToken);
        if (document is null)
        {
            return CommonErrors.NotFound;
        }

        if (request.Input.Approved == true)
        {
            document.Approve(request.Input.ExpiresAt);
            await audit.WriteAsync(request.ActorUserId, "courier.document.approved", document.Id.ToString(), cancellationToken);
            return Result.Success();
        }

        var rejected = document.Reject(request.Input.Reason!);
        if (rejected.IsSuccess)
        {
            await audit.WriteAsync(request.ActorUserId, "courier.document.rejected", document.Id.ToString(), cancellationToken);
        }

        return rejected;
    }

    public async ValueTask<Result<AdminFleetDto>> Handle(CreateAdminFleet request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        var input = request.Input;
        if (scope is null || !scope.Allows(input.CityId))
        {
            return CommonErrors.Forbidden;
        }

        if (!await cities.IsActiveAsync(input.CityId, cancellationToken))
        {
            return UnknownCity;
        }

        var confirmed = await confirmation.VerifyAsync(request.ActorUserId, input.Password!, cancellationToken);
        if (confirmed.IsFailure)
        {
            return confirmed.Error;
        }

        var phone = PhoneNumber.Create(input.ManagerPhone);
        if (phone.IsFailure)
        {
            return phone.Error;
        }

        var manager = await users.EnsureUserAsync(phone.Value, cancellationToken);
        if (manager.IsFailure)
        {
            return manager.Error;
        }

        if (await reviews.FleetManagerExistsAsync(manager.Value, cancellationToken))
        {
            return ExistingFleet;
        }

        var fleet = Fleet.Create(input.Name!, input.Type == "taxi" ? FleetType.Taxi : FleetType.MotorTeam,
            manager.Value, clock.GetUtcNow());
        if (fleet.IsFailure)
        {
            return fleet.Error;
        }

        fleet.Value.AssignCity(input.CityId);
        reviews.AddFleet(fleet.Value);
        await audit.WriteAsync(request.ActorUserId, "fleet.created", fleet.Value.Id.ToString(), cancellationToken);
        return AdminFleetDto.From(fleet.Value);
    }
}

public sealed class IndependentCourierReviewer(IAdminCourierStore couriers, IPartnerDocTypes docTypes, ICityDirectory cities,
    IAdminAuditLog audit, TimeProvider clock)
{
    private static readonly Error UnknownCity = new("CITY_UNKNOWN", "The city is not active.", ErrorKind.Validation);
    private static readonly Error CityRequired = new("COURIER_CITY_REQUIRED",
        "Assign the courier to an active city before approval.", ErrorKind.Conflict);
    private static readonly Error DocumentsIncomplete = new("DOCUMENTS_INCOMPLETE",
        "Approve the required documents before approving the courier.", ErrorKind.Conflict);

    public async Task<Result> DecideAsync(Domain.Courier courier, Guid actor, CourierReviewInput decision, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(courier);
        ArgumentNullException.ThrowIfNull(decision);
        if (courier.Status != CourierStatus.Pending)
        {
            return OnboardingErrors.AlreadyRegistered;
        }

        var now = clock.GetUtcNow();
        var approved = decision.Approved == true;
        var result = approved ? await ApproveAsync(courier, decision.CityId, now, ct) : courier.Reject(decision.Reason!, now);
        if (result.IsSuccess)
        {
            await audit.WriteAsync(actor, approved ? "courier.approved" : "courier.rejected", courier.Id.ToString(), ct);
        }

        return result;
    }

    private async Task<Result> ApproveAsync(Domain.Courier courier, Guid? city, DateTimeOffset now, CancellationToken ct)
    {
        if (city is not { } cityId)
        {
            return CityRequired;
        }

        if (!await cities.IsActiveAsync(cityId, ct))
        {
            return UnknownCity;
        }

        var definitions = await docTypes.ActiveAsync(PartnerKind.Courier, ct);
        var documents = await couriers.DocumentsAsync(courier.UserId, ct);
        var today = OnboardingTime.Today(now);
        var approved = documents.Where(doc => doc.Status == PartnerDocumentStatus.Approved
                && (doc.ExpiresAt is null || doc.ExpiresAt >= today))
            .Select(doc => doc.DocTypeId).ToHashSet();
        if (definitions.Any(type => type.Required && !approved.Contains(type.Id)))
        {
            return DocumentsIncomplete;
        }

        courier.AssignCity(cityId);
        return courier.Approve(now);
    }
}

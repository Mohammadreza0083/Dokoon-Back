using System.Text.Json.Serialization;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Content.Contracts;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Onboarding.Application.Abstractions;
using Dokoon.Modules.Onboarding.Application.Registration;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Onboarding.Application.Admin;

public static class RegistrationAdminPolicy
{
    public const string Review = "partners.review";
}

public sealed record AdminRegistrationRow(Guid Id, string Kind, string Name, string Applicant, string Phone, string Area,
    DateTimeOffset SubmittedAt, string Status, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CityId);
public sealed record AdminRegistrationPage(int Page, int PageSize, int Total, IReadOnlyList<AdminRegistrationRow> Items);
public sealed record AdminRegistrationDocument(string Key, string Label, string Type, string? Description);
public sealed record AdminRegistrationDto(Guid Id, string Kind, string Name, string Applicant, string Phone, string Area,
    DateTimeOffset SubmittedAt, string Status, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CityId,
    IReadOnlyList<AdminRegistrationDocument> Documents, string? RejectReason, string? AcceptedTermsVersion);
public sealed record RegistrationDocumentUrl(string Url, DateTimeOffset ExpiresAt);

public interface IAdminRestaurantApplications
{
    Task<(int Total, IReadOnlyList<RestaurantApplication> Rows)> ListAsync(Guid? cityId, RestaurantApplicationStatus status,
        string? search, int skip, int take, CancellationToken ct);
    Task<RestaurantApplication?> FindAsync(Guid id, Guid? cityId, bool track, CancellationToken ct);
}

public sealed record ListRegistrationsQuery(Guid ActorUserId, Guid? CityId, string? Kind, string Status, string? Search,
    int Page, int PageSize) : IQuery<Result<AdminRegistrationPage>>, IAdminRequest
{
    public string Permission => RegistrationAdminPolicy.Review;
}

public sealed record GetRegistrationQuery(Guid ActorUserId, Guid Id) : IQuery<Result<AdminRegistrationDto>>, IAdminRequest
{
    public string Permission => RegistrationAdminPolicy.Review;
}

public sealed record ViewRegistrationDocumentCommand(Guid ActorUserId, Guid Id, string DocKey)
    : ICommand<Result<RegistrationDocumentUrl>>, IAdminRequest
{
    public string Permission => RegistrationAdminPolicy.Review;
}

public sealed record DecideRegistrationCommand(Guid ActorUserId, Guid Id, string? Decision, string? Reason)
    : ICommand<Result<AdminRegistrationDto>>, IAdminRequest
{
    public string Permission => RegistrationAdminPolicy.Review;
}

public sealed class ListRegistrationsQueryValidator : AbstractValidator<ListRegistrationsQuery>
{
    public ListRegistrationsQueryValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.CityId).NotEqual(Guid.Empty);
        RuleFor(query => query.Kind).Must(kind => kind is "RESTAURANT" or "COURIER");
        RuleFor(query => query.Status).Must(status => status is "PENDING" or "APPROVED" or "REJECTED");
        RuleFor(query => query.Search).MaximumLength(100);
        RuleFor(query => query.Page).InclusiveBetween(1, int.MaxValue / 100);
        RuleFor(query => query.PageSize).InclusiveBetween(1, 100);
    }
}

public sealed class GetRegistrationQueryValidator : AbstractValidator<GetRegistrationQuery>
{
    public GetRegistrationQueryValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.Id).NotEmpty();
    }
}

public sealed class ViewRegistrationDocumentCommandValidator : AbstractValidator<ViewRegistrationDocumentCommand>
{
    public ViewRegistrationDocumentCommandValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.DocKey).NotEmpty().MaximumLength(64);
    }
}

public sealed class DecideRegistrationCommandValidator : AbstractValidator<DecideRegistrationCommand>
{
    public DecideRegistrationCommandValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Decision).Must(decision => decision is "APPROVE" or "REJECT");
        RuleFor(command => command.Reason).MaximumLength(RestaurantApplication.RejectReasonMaxLength);
        RuleFor(command => command.Reason).Must(reason => reason?.Trim().Length >= 5)
            .When(command => command.Decision == "REJECT");
    }
}

public sealed class RegistrationAdminHandler(IAdminCityScope scopes, IAdminRestaurantApplications store, IPartnerDocuments documents,
    IPartnerDocTypes types, IUploadQuery uploads, IUserDirectory users, IPublicCityNames cities, IAdminAuditLog audit, TimeProvider clock,
    IAdminCourierReviewStore courierStore, IndependentCourierReviewer courierReviewer, IRestaurantTermsAcceptance termsAcceptance)
    : IQueryHandler<ListRegistrationsQuery, Result<AdminRegistrationPage>>,
      IQueryHandler<GetRegistrationQuery, Result<AdminRegistrationDto>>,
      ICommandHandler<ViewRegistrationDocumentCommand, Result<RegistrationDocumentUrl>>,
      ICommandHandler<DecideRegistrationCommand, Result<AdminRegistrationDto>>
{
    public async ValueTask<Result<AdminRegistrationPage>> Handle(ListRegistrationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var scope = await scopes.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var city = scope.CityId ?? query.CityId;
        var skip = (query.Page - 1) * query.PageSize;
        var search = query.Search?.Trim();
        if (query.Kind == "COURIER")
        {
            var courierStatus = query.Status switch
            {
                "APPROVED" => CourierStatus.Approved,
                "REJECTED" => CourierStatus.Rejected,
                _ => CourierStatus.Pending,
            };
            var (count, couriers) = await courierStore.RegistrationPageAsync(city, courierStatus, search, skip, query.PageSize,
                cancellationToken);
            var entries = new List<AdminRegistrationRow>(couriers.Count);
            foreach (var courier in couriers)
            {
                entries.Add(await MapAsync(Registration.From(courier), cancellationToken));
            }

            return new AdminRegistrationPage(query.Page, query.PageSize, count, entries);
        }

        var status = query.Status switch
        {
            "APPROVED" => RestaurantApplicationStatus.Active,
            "REJECTED" => RestaurantApplicationStatus.Rejected,
            _ => RestaurantApplicationStatus.Pending,
        };
        var (total, rows) = await store.ListAsync(city, status, search, skip, query.PageSize, cancellationToken);
        var items = new List<AdminRegistrationRow>(rows.Count);
        foreach (var row in rows)
        {
            items.Add(await MapAsync(Registration.From(row), cancellationToken));
        }

        return new AdminRegistrationPage(query.Page, query.PageSize, total, items);
    }

    public async ValueTask<Result<AdminRegistrationDto>> Handle(GetRegistrationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var found = await FindAsync(query.ActorUserId, query.Id, track: false, cancellationToken);
        return found.IsFailure ? found.Error : await DetailAsync(found.Value, cancellationToken);
    }

    public async ValueTask<Result<RegistrationDocumentUrl>> Handle(ViewRegistrationDocumentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var found = await FindAsync(command.ActorUserId, command.Id, track: false, cancellationToken);
        if (found.IsFailure)
        {
            return found.Error;
        }

        var registration = found.Value;
        var available = await types.ActiveAsync(registration.Kind, cancellationToken);
        var typeId = available.SingleOrDefault(type => type.Key == command.DocKey)?.Id;
        var owner = registration.UserId;
        var document = typeId is { } id
            ? await documents.FindAsync(owner, registration.DocumentOwner, id, cancellationToken)
            : null;
        if (document is null)
        {
            return CommonErrors.NotFound;
        }

        var issuedAt = clock.GetUtcNow();
        var url = await uploads.SignedUrlAsync(document.UploadId, owner, cancellationToken);
        if (url is null)
        {
            return CommonErrors.NotFound;
        }

        await audit.WriteAsync(command.ActorUserId, registration.Courier is null
            ? "restaurant.registration.document.viewed" : "courier.registration.document.viewed", document.Id.ToString(), cancellationToken);
        return new RegistrationDocumentUrl(url.AbsoluteUri, issuedAt.AddMinutes(10));
    }

    public async ValueTask<Result<AdminRegistrationDto>> Handle(DecideRegistrationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var found = await FindAsync(command.ActorUserId, command.Id, track: true, cancellationToken);
        if (found.IsFailure)
        {
            return found.Error;
        }

        var registration = found.Value;
        var approve = command.Decision == "APPROVE";
        if (registration.Courier is { } courier)
        {
            var outcome = await courierReviewer.DecideAsync(courier, command.ActorUserId,
                new CourierReviewInput(approve, courier.CityId, command.Reason), cancellationToken);
            return outcome.IsFailure ? outcome.Error : await DetailAsync(Registration.From(courier), cancellationToken);
        }

        var application = registration.Restaurant!;
        if (application.Status != RestaurantApplicationStatus.Pending)
        {
            return OnboardingErrors.AlreadyRegistered;
        }

        var now = clock.GetUtcNow();
        if (approve)
        {
            var available = await types.ActiveAsync(PartnerKind.Restaurant, cancellationToken);
            var uploaded = await documents.ListAsync(application.ManagerUserId, DocumentOwner.Restaurant, cancellationToken);
            var verifiedIds = uploaded.Where(doc => doc.Status != PartnerDocumentStatus.Rejected)
                .Select(doc => doc.DocTypeId).ToHashSet();
            if (available.Any(type => type.Required && type.Stage == "registration" && !verifiedIds.Contains(type.Id)))
            {
                return OnboardingErrors.AlreadyRegistered;
            }

            foreach (var doc in uploaded.Where(doc => doc.Status == PartnerDocumentStatus.Waiting))
            {
                doc.Approve(expiresAt: null);
            }
        }

        var decision = approve ? application.Approve(now) : application.Reject(command.Reason!, now);
        if (decision.IsFailure)
        {
            return decision.Error;
        }

        await audit.WriteAsync(command.ActorUserId, approve ? "restaurant.registration.approved" : "restaurant.registration.rejected",
            application.Id.ToString(), cancellationToken);
        return await DetailAsync(Registration.From(application), cancellationToken);
    }

    private async ValueTask<Result<Registration>> FindAsync(Guid actor, Guid id, bool track, CancellationToken ct)
    {
        var scope = await scopes.GetAsync(actor, ct);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var application = await store.FindAsync(id, scope.CityId, track, ct);
        if (application is not null)
        {
            return Registration.From(application);
        }

        var courier = await courierStore.FindRegistrationAsync(id, scope.CityId, track, ct);
        return courier is null ? CommonErrors.NotFound : Registration.From(courier);
    }

    private async ValueTask<AdminRegistrationDto> DetailAsync(Registration registration, CancellationToken ct)
    {
        var row = await MapAsync(registration, ct);
        var available = await types.ActiveAsync(registration.Kind, ct);
        var uploaded = await documents.ListAsync(registration.UserId, registration.DocumentOwner, ct);
        var uploadedIds = uploaded.Select(doc => doc.DocTypeId).ToHashSet();
        var list = available.Where(type => uploadedIds.Contains(type.Id))
            .Select(type => new AdminRegistrationDocument(type.Key, type.Label,
                type.Accept.All(format => format.StartsWith("image/", StringComparison.Ordinal)) ? "IMAGE" : "FILE", type.Hint)).ToArray();
        var termsVersion = registration.Kind == PartnerKind.Restaurant
            ? await termsAcceptance.RegistrationVersionAsync(registration.UserId, ct)
            : null;
        return new AdminRegistrationDto(row.Id, row.Kind, row.Name, row.Applicant, row.Phone, row.Area, row.SubmittedAt,
            row.Status, row.CityId, list, registration.RejectReason, termsVersion);
    }

    private async ValueTask<AdminRegistrationRow> MapAsync(Registration registration, CancellationToken ct)
    {
        var phone = await users.PhoneOfAsync(registration.UserId, ct);
        var city = registration.CityId is { } cityId ? await cities.GetNameAsync(cityId, ct) : null;
        return new AdminRegistrationRow(registration.Id, registration.Kind == PartnerKind.Courier ? "COURIER" : "RESTAURANT",
            registration.Name, registration.Name, phone is { Length: >= 4 } ? $"*******{phone[^4..]}" : "", city ?? "",
            registration.SubmittedAt, registration.Status, registration.CityId);
    }

    private sealed record Registration(Guid Id, Guid UserId, Guid? CityId, string Name, string Status,
        DateTimeOffset SubmittedAt, string? RejectReason, PartnerKind Kind, DocumentOwner DocumentOwner,
        RestaurantApplication? Restaurant, Domain.Courier? Courier)
    {
        public static Registration From(RestaurantApplication app) => new(app.Id, app.ManagerUserId, app.CityId, app.Name,
            app.Status == RestaurantApplicationStatus.Active ? "APPROVED" : app.Status.ToString().ToUpperInvariant(),
            app.SubmittedAt, app.RejectReason, PartnerKind.Restaurant, Domain.DocumentOwner.Restaurant, app, null);

        public static Registration From(Domain.Courier courier) => new(courier.Id, courier.UserId, courier.CityId, courier.Name,
            courier.Status == CourierStatus.Suspended ? "APPROVED" : courier.Status.ToString().ToUpperInvariant(),
            courier.CreatedAt, courier.RejectReason, PartnerKind.Courier, Domain.DocumentOwner.Courier, null, courier);
    }
}

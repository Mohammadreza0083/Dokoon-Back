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
    DateTimeOffset SubmittedAt, string Status, Guid CityId);
public sealed record AdminRegistrationPage(int Page, int PageSize, int Total, IReadOnlyList<AdminRegistrationRow> Items);
public sealed record AdminRegistrationDocument(string Key, string Label, string Type, string? Description);
public sealed record AdminRegistrationDto(Guid Id, string Kind, string Name, string Applicant, string Phone, string Area,
    DateTimeOffset SubmittedAt, string Status, Guid CityId, IReadOnlyList<AdminRegistrationDocument> Documents, string? RejectReason,
    string? AcceptedTermsVersion);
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
        RuleFor(query => query.Kind).Equal("RESTAURANT", StringComparer.Ordinal).NotEmpty();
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
    IPartnerDocTypes types, IUploadQuery uploads, IUserDirectory users, IPublicCityNames cities, IAdminAuditLog audit, TimeProvider clock, IRestaurantTermsAcceptance termsAcceptance)
    : IQueryHandler<ListRegistrationsQuery, Result<AdminRegistrationPage>>,
      IQueryHandler<GetRegistrationQuery, Result<AdminRegistrationDto>>,
      ICommandHandler<ViewRegistrationDocumentCommand, Result<RegistrationDocumentUrl>>,
      ICommandHandler<DecideRegistrationCommand, Result<AdminRegistrationDto>>
{
    public async ValueTask<Result<AdminRegistrationPage>> Handle(ListRegistrationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var scope = await scopes.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null || query.CityId is { } requested && !scope.Allows(requested))
        {
            return CommonErrors.Forbidden;
        }

        var status = query.Status switch
        {
            "APPROVED" => RestaurantApplicationStatus.Active,
            "REJECTED" => RestaurantApplicationStatus.Rejected,
            _ => RestaurantApplicationStatus.Pending,
        };
        var (total, rows) = await store.ListAsync(scope.CityId ?? query.CityId, status, query.Search?.Trim(),
            (query.Page - 1) * query.PageSize, query.PageSize, cancellationToken);
        var items = new List<AdminRegistrationRow>(rows.Count);
        foreach (var row in rows)
        {
            items.Add(await MapAsync(row, cancellationToken));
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

        var available = await types.ActiveAsync(PartnerKind.Restaurant, cancellationToken);
        var typeId = available.SingleOrDefault(type => type.Key == command.DocKey)?.Id;
        var owner = found.Value.ManagerUserId;
        var document = typeId is { } id
            ? await documents.FindAsync(owner, DocumentOwner.Restaurant, id, cancellationToken)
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

        await audit.WriteAsync(command.ActorUserId, "restaurant.registration.document.viewed", document.Id.ToString(), cancellationToken);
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

        var application = found.Value;
        if (application.Status != RestaurantApplicationStatus.Pending)
        {
            return OnboardingErrors.AlreadyRegistered;
        }

        var now = clock.GetUtcNow();
        var approve = command.Decision == "APPROVE";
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
        return await DetailAsync(application, cancellationToken);
    }

    private async ValueTask<Result<RestaurantApplication>> FindAsync(Guid actor, Guid id, bool track, CancellationToken ct)
    {
        var scope = await scopes.GetAsync(actor, ct);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var application = await store.FindAsync(id, scope.CityId, track, ct);
        return application is null ? CommonErrors.NotFound : application;
    }

    private async ValueTask<AdminRegistrationDto> DetailAsync(RestaurantApplication app, CancellationToken ct)
    {
        var row = await MapAsync(app, ct);
        var available = await types.ActiveAsync(PartnerKind.Restaurant, ct);
        var uploaded = await documents.ListAsync(app.ManagerUserId, DocumentOwner.Restaurant, ct);
        var uploadedIds = uploaded.Select(doc => doc.DocTypeId).ToHashSet();
        var list = available.Where(type => uploadedIds.Contains(type.Id))
            .Select(type => new AdminRegistrationDocument(type.Key, type.Label,
                type.Accept.All(format => format.StartsWith("image/", StringComparison.Ordinal)) ? "IMAGE" : "FILE", type.Hint)).ToArray();
        return new AdminRegistrationDto(row.Id, row.Kind, row.Name, row.Applicant, row.Phone, row.Area, row.SubmittedAt,
            row.Status, row.CityId, list, app.RejectReason,
            await termsAcceptance.RegistrationVersionAsync(app.ManagerUserId, ct));
    }

    private async ValueTask<AdminRegistrationRow> MapAsync(RestaurantApplication app, CancellationToken ct)
    {
        var phone = await users.PhoneOfAsync(app.ManagerUserId, ct);
        var city = await cities.GetNameAsync(app.CityId, ct);
        var status = app.Status == RestaurantApplicationStatus.Active ? "APPROVED" : app.Status.ToString().ToUpperInvariant();
        return new AdminRegistrationRow(app.Id, "RESTAURANT", app.Name, app.Name,
            phone is { Length: >= 4 } ? $"*******{phone[^4..]}" : "", city ?? "", app.SubmittedAt, status, app.CityId);
    }
}

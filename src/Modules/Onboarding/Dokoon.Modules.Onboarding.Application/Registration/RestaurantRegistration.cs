using System.Text.Json.Serialization;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Content.Contracts;
using Dokoon.Modules.Finance.Contracts;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Onboarding.Application.Abstractions;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Onboarding.Application.Registration;

/// <summary>Restaurant contract: RegistrationRequest (docs are uploaded file ids).</summary>
public sealed record RegistrationDocumentInput(Guid DocTypeId, Guid UploadId);

public sealed record RestaurantRegistrationInput(
    string? Name,
    string? Address,
    double? Lat,
    double? Lng,
    string? Sheba,
    bool? AllowCash,
    IReadOnlyList<RegistrationDocumentInput>? Docs,
    string? AcceptedTermsVersion = null,
    string? DeliveryProvider = null,
    long? OwnCourierFee = null,
    double? OwnCourierRadiusKm = null);

public sealed record RegistrationAcceptedDto(string Status);

public sealed record RegistrationStatusDto(
    string Status,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Reason,
    IReadOnlyList<Guid> MissingDocTypeIds);

public sealed record SubmitRestaurantRegistrationCommand(Guid UserId, RestaurantRegistrationInput Input) : ICommand<Result<RegistrationAcceptedDto>>;

public sealed record GetRestaurantRegistrationStatusQuery(Guid UserId) : IQuery<Result<RegistrationStatusDto>>;

public sealed class SubmitRestaurantRegistrationValidator : AbstractValidator<SubmitRestaurantRegistrationCommand>
{
    public SubmitRestaurantRegistrationValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Input.Name).Must(name => name?.Trim().Length is >= RestaurantApplication.NameMinLength and <= RestaurantApplication.NameMaxLength);
        RuleFor(x => x.Input.Address).Must(address => address?.Trim().Length is >= RestaurantApplication.AddressMinLength and <= RestaurantApplication.AddressMaxLength);
        RuleFor(x => x.Input.Lat).Must(lat => lat is >= -90 and <= 90);
        RuleFor(x => x.Input.Lng).Must(lng => lng is >= -180 and <= 180);
        RuleFor(x => x.Input.Sheba).NotEmpty();
        RuleFor(x => x.Input.AcceptedTermsVersion).MaximumLength(IPartnerTerms.MaxVersionLength);
        RuleFor(x => x.Input.DeliveryProvider).Must(provider => provider is null or "RESTAURANT" or "LOGHMECHI");
        RuleFor(x => x.Input.OwnCourierFee).Must(fee => fee is >= 0)
            .When(x => x.Input.DeliveryProvider == "RESTAURANT");
        RuleFor(x => x.Input.OwnCourierRadiusKm).Must(radius => radius is > 0 && double.IsFinite(radius.Value))
            .When(x => x.Input.DeliveryProvider == "RESTAURANT");
        RuleFor(x => x.Input.Docs).Must(docs => docs is null or { Count: <= 10 });
        RuleFor(x => x.Input.Docs).Must(docs => docs is null
                || docs.Select(doc => doc.DocTypeId).Distinct().Count() == docs.Count)
            .WithMessage("Each document type may appear once.");
    }
}

public sealed class GetRestaurantRegistrationStatusValidator : AbstractValidator<GetRestaurantRegistrationStatusQuery>
{
    public GetRestaurantRegistrationStatusValidator() => RuleFor(x => x.UserId).NotEmpty();
}

/// <summary>
/// B-28 registration. The session supplies the manager; the city comes from the point, the document
/// types from Content and upload ownership from Media. No identifier of the owner ever comes from the body.
/// </summary>
public sealed class RestaurantRegistrationHandler(
    IRestaurantApplications applications,
    IPartnerDocuments documents,
    IPartnerDocTypes docTypes,
    IServiceAreaQuery serviceArea,
    IUploadQuery uploads,
    IManagedRestaurantDirectory managed,
    IPartnerTerms terms,
    IRestaurantTermsAcceptance termsAcceptance,
    TimeProvider clock,
    IGlobalFinancePolicy finance)
    : ICommandHandler<SubmitRestaurantRegistrationCommand, Result<RegistrationAcceptedDto>>,
      IQueryHandler<GetRestaurantRegistrationStatusQuery, Result<RegistrationStatusDto>>
{
    public async ValueTask<Result<RegistrationAcceptedDto>> Handle(SubmitRestaurantRegistrationCommand command, CancellationToken cancellationToken)
    {
        var input = command.Input;
        if (input.DeliveryProvider == "RESTAURANT" && (await finance.ReadAsync(cancellationToken)).OwnCourierLimits is { } limits)
        {
            var fields = new Dictionary<string, string[]>(StringComparer.Ordinal);
            if (input.OwnCourierFee > limits.MaxFee)
            {
                fields["ownCourierFee"] = ["The fee is above the platform limit."];
            }

            if (input.OwnCourierRadiusKm > limits.MaxRadiusKm)
            {
                fields["ownCourierRadiusKm"] = ["The radius is above the platform limit."];
            }

            if (fields.Count > 0)
            {
                return CommonErrors.Validation(fields);
            }
        }

        var sheba = Sheba.Create(input.Sheba);
        if (sheba.IsFailure)
        {
            return sheba.Error.AtField("sheba");
        }

        var point = GeoPoint.Create(input.Lat!.Value, input.Lng!.Value);
        if (point.IsFailure)
        {
            return point.Error.AtField("location");
        }

        var cityId = await serviceArea.CityAtAsync(point.Value, cancellationToken);
        if (cityId is null)
        {
            return OnboardingErrors.OutOfZone;
        }

        var existing = await applications.FindAsync(command.UserId, cancellationToken);
        if (existing is not null && existing.Status != RestaurantApplicationStatus.Rejected)
        {
            return OnboardingErrors.AlreadyRegistered;
        }

        // An old seed restaurant is already active for this manager, even without an application row.
        if (await managed.HasActiveForManagerAsync(command.UserId, cancellationToken))
        {
            return OnboardingErrors.AlreadyRegistered;
        }

        var types = await docTypes.ActiveAsync(PartnerKind.Restaurant, cancellationToken);
        var known = types.Select(type => type.Id).ToHashSet();
        var docs = input.Docs ?? [];
        foreach (var doc in docs)
        {
            if (!known.Contains(doc.DocTypeId))
            {
                return OnboardingErrors.DocTypeUnknown;
            }

            if (await uploads.GetOwnedAsync(doc.UploadId, command.UserId, cancellationToken) is null)
            {
                return OnboardingErrors.UploadNotFound;
            }
        }

        var currentTerms = await terms.GetCurrentVersionAsync(cancellationToken);
        if (currentTerms is null || !string.Equals(currentTerms, input.AcceptedTermsVersion, StringComparison.Ordinal))
        {
            return new Error("TERMS_NOT_ACCEPTED", "Accept the current restaurant partner terms before registering.", ErrorKind.Validation);
        }

        var registration = new RestaurantRegistration(
            input.Name!, input.Address!, point.Value.Lat, point.Value.Lng, cityId.Value, sheba.Value, input.AllowCash ?? false,
            input.DeliveryProvider, input.OwnCourierFee, input.OwnCourierRadiusKm);
        var now = clock.GetUtcNow();
        if (existing is null)
        {
            var submitted = RestaurantApplication.Submit(command.UserId, registration, now);
            if (submitted.IsFailure)
            {
                return submitted.Error;
            }

            applications.Add(submitted.Value);
        }
        else
        {
            var resubmitted = existing.Resubmit(registration, now);
            if (resubmitted.IsFailure)
            {
                return resubmitted.Error;
            }
        }

        foreach (var doc in docs)
        {
            await AttachAsync(command.UserId, doc.DocTypeId, doc.UploadId, now, cancellationToken);
        }

        await termsAcceptance.RecordAsync(command.UserId, currentTerms, now, true, cancellationToken);
        return new RegistrationAcceptedDto("pending");
    }

    public async ValueTask<Result<RegistrationStatusDto>> Handle(GetRestaurantRegistrationStatusQuery query, CancellationToken cancellationToken)
    {
        var application = await applications.FindAsync(query.UserId, cancellationToken);
        if (application is null)
        {
            return new RegistrationStatusDto("new", null, []);
        }

        var types = await docTypes.ActiveAsync(PartnerKind.Restaurant, cancellationToken);
        var uploaded = await documents.UploadedDocTypeIdsAsync(query.UserId, DocumentOwner.Restaurant, cancellationToken);
        var missing = types
            .Where(type => type.Required && type.Stage == "registration" && !uploaded.Contains(type.Id))
            .Select(type => type.Id)
            .ToArray();
        var status = application.Status switch
        {
            RestaurantApplicationStatus.Rejected => "rejected",
            RestaurantApplicationStatus.Active => "active",
            _ => missing.Length > 0 ? "needs_docs" : "pending",
        };
        var reason = application.Status == RestaurantApplicationStatus.Rejected ? application.RejectReason : null;
        return new RegistrationStatusDto(status, reason, missing);
    }

    private async Task AttachAsync(Guid owner, Guid docTypeId, Guid uploadId, DateTimeOffset now, CancellationToken ct)
    {
        var document = await documents.FindAsync(owner, DocumentOwner.Restaurant, docTypeId, ct);
        if (document is null)
        {
            documents.Add(PartnerDocument.Submit(owner, DocumentOwner.Restaurant, docTypeId, uploadId, now));
        }
        else
        {
            document.Resubmit(uploadId, now);
        }
    }
}

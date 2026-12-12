using Dokoon.Modules.Content.Contracts;
using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Onboarding.Application.Abstractions;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Onboarding.Application.Registration;

public sealed record AttachRestaurantDocumentInput(Guid DocTypeId, Guid UploadId);

public sealed record AttachRestaurantDocumentCommand(Guid UserId, Guid DocTypeId, Guid UploadId) : ICommand<Result>;

public sealed record GetRestaurantDocTypesQuery(Guid UserId) : IQuery<Result<IReadOnlyList<RestaurantDocTypeDto>>>;

/// <summary>Restaurant contract: DocType (stage and whether this user already uploaded it).</summary>
public sealed record RestaurantDocTypeDto(
    Guid Id,
    string Label,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Hint,
    bool Required,
    IReadOnlyList<string> Accept,
    int MaxMb,
    string Stage,
    bool Uploaded);

public sealed class AttachRestaurantDocumentValidator : AbstractValidator<AttachRestaurantDocumentCommand>
{
    public AttachRestaurantDocumentValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.DocTypeId).NotEmpty();
        RuleFor(x => x.UploadId).NotEmpty();
    }
}

public sealed class GetRestaurantDocTypesValidator : AbstractValidator<GetRestaurantDocTypesQuery>
{
    public GetRestaurantDocTypesValidator() => RuleFor(x => x.UserId).NotEmpty();
}

/// <summary>B-28: attach an uploaded file to a document type, and list the types with their upload state.</summary>
public sealed class RestaurantDocumentsHandler(
    IRestaurantApplications applications,
    IPartnerDocuments documents,
    IPartnerDocTypes docTypes,
    IUploadQuery uploads,
    TimeProvider clock)
    : ICommandHandler<AttachRestaurantDocumentCommand, Result>,
      IQueryHandler<GetRestaurantDocTypesQuery, Result<IReadOnlyList<RestaurantDocTypeDto>>>
{
    public async ValueTask<Result> Handle(AttachRestaurantDocumentCommand command, CancellationToken cancellationToken)
    {
        var application = await applications.FindAsync(command.UserId, cancellationToken);
        if (application is null)
        {
            return OnboardingErrors.NotRegistered;
        }

        var types = await docTypes.ActiveAsync(PartnerKind.Restaurant, cancellationToken);
        if (!types.Any(type => type.Id == command.DocTypeId))
        {
            return OnboardingErrors.DocTypeUnknown;
        }

        if (await uploads.GetOwnedAsync(command.UploadId, command.UserId, cancellationToken) is null)
        {
            return OnboardingErrors.UploadNotFound;
        }

        var now = clock.GetUtcNow();
        var document = await documents.FindAsync(command.UserId, DocumentOwner.Restaurant, command.DocTypeId, cancellationToken);
        if (document is null)
        {
            documents.Add(PartnerDocument.Submit(command.UserId, DocumentOwner.Restaurant, command.DocTypeId, command.UploadId, now));
        }
        else
        {
            document.Resubmit(command.UploadId, now);
        }

        return Result.Success();
    }

    public async ValueTask<Result<IReadOnlyList<RestaurantDocTypeDto>>> Handle(GetRestaurantDocTypesQuery query, CancellationToken cancellationToken)
    {
        var types = await docTypes.ActiveAsync(PartnerKind.Restaurant, cancellationToken);
        var uploaded = await documents.UploadedDocTypeIdsAsync(query.UserId, DocumentOwner.Restaurant, cancellationToken);
        IReadOnlyList<RestaurantDocTypeDto> answer = types
            .Select(type => new RestaurantDocTypeDto(
                type.Id, type.Label, type.Hint, type.Required, type.Accept, type.MaxMb, type.Stage, uploaded.Contains(type.Id)))
            .ToList();
        return Result<IReadOnlyList<RestaurantDocTypeDto>>.Success(answer);
    }
}

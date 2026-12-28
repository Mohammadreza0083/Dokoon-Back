using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Media.Application.Abstractions;
using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Media.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Media.Application.UploadImage;

public sealed record UploadBannerImage(Guid ActorUserId, Stream Content, long Length)
    : ICommand<Result<UploadedBannerImage>>, IAdminRequest, INonTransactionalCommand
{
    public string Permission => AdminBannerPermissions.Manage;
}

public sealed record UploadedBannerImage(Guid ImageId, string Url);

public sealed class UploadBannerImageValidator : AbstractValidator<UploadBannerImage>
{
    public UploadBannerImageValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Length).GreaterThan(0);
    }
}

public sealed class UploadBannerImageHandler(IAdminCityScope scopes, IImageProcessor images, IObjectStorage storage,
    IUploadRepository uploads, TimeProvider clock) : ICommandHandler<UploadBannerImage, Result<UploadedBannerImage>>
{
    public async ValueTask<Result<UploadedBannerImage>> Handle(UploadBannerImage command, CancellationToken cancellationToken)
    {
        if (await scopes.GetAsync(command.ActorUserId, cancellationToken) is null)
        {
            return CommonErrors.Forbidden;
        }

        var upload = await ImageIngestion.IngestAsync(command.Content, command.Length, command.ActorUserId,
            images, storage, uploads, clock, cancellationToken, forBanner: true);
        return upload.IsFailure ? upload.Error : new UploadedBannerImage(upload.Value.Id,
            storage.SignedGetUrl(upload.Value.StorageKey, MediaPolicy.SignedUrlLifetime).AbsoluteUri);
    }
}

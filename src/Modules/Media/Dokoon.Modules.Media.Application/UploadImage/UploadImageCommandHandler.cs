using Dokoon.Modules.Media.Application.Abstractions;
using Dokoon.Modules.Media.Domain;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Media.Application.UploadImage;

/// <summary>size ← sniff ← re-encode ← store ← record ← signed URL. Nothing is stored for a refused file.</summary>
public sealed class UploadImageCommandHandler(
    IImageProcessor images, IObjectStorage storage, IUploadRepository uploads, TimeProvider clock)
    : ICommandHandler<UploadImageCommand, Result<UploadedImage>>
{
    public async ValueTask<Result<UploadedImage>> Handle(UploadImageCommand command, CancellationToken cancellationToken)
    {
        var upload = await ImageIngestion.IngestAsync(
            command.Content, command.DeclaredLength, command.OwnerId, images, storage, uploads, clock, cancellationToken, command.Purpose == "ticket");
        if (upload.IsFailure)
        {
            return upload.Error;
        }

        return new UploadedImage(
            upload.Value.Id.ToString(),
            storage.SignedGetUrl(upload.Value.StorageKey, MediaPolicy.SignedUrlLifetime).ToString());
    }
}

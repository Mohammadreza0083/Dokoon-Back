using Dokoon.Modules.Media.Application.Abstractions;
using Dokoon.Modules.Media.Application.UploadImage;
using Dokoon.Modules.Media.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Media.Infrastructure;

/// <summary>See <see cref="IPrivateImageIngest"/>: the same pipeline as POST /uploads, without a signed URL.</summary>
internal sealed class PrivateImageIngest(
    IImageProcessor images, IObjectStorage storage, IUploadRepository uploads, TimeProvider clock) : IPrivateImageIngest
{
    public async Task<Result<Guid>> IngestAsync(Stream content, long? declaredLength, Guid ownerId, CancellationToken ct)
    {
        var upload = await ImageIngestion.IngestAsync(content, declaredLength, ownerId, images, storage, uploads, clock, ct);
        return upload.IsFailure ? upload.Error : upload.Value.Id;
    }
}

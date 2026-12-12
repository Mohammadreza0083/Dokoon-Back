using Dokoon.SharedKernel;

namespace Dokoon.Modules.Media.Contracts;

public interface IPrivateImageIngest
{
    /// <summary>The image size limit, the same as POST /uploads; endpoints size their body limit from it.</summary>
    public const long MaxBytes = 5 * 1024 * 1024;

    Task<Result<Guid>> IngestAsync(Stream content, long? declaredLength, Guid ownerId, CancellationToken ct);
}

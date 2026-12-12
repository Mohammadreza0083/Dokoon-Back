using Dokoon.SharedKernel;

namespace Dokoon.Modules.Media.Contracts;

public interface IPrivateImageIngest
{
    /// <summary>
    /// The image size limit, the same as POST /uploads; endpoints size their body limit from it.
    /// Contracts cannot see the Media policy constant, so a Media test asserts the two stay equal.
    /// </summary>
    public const long MaxBytes = 5 * 1024 * 1024;

    Task<Result<Guid>> IngestAsync(Stream content, long? declaredLength, Guid ownerId, CancellationToken ct);
}

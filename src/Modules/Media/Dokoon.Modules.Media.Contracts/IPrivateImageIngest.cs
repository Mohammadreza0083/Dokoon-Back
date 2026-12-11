// TDD skeleton (E5)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Media.Contracts;

public interface IPrivateImageIngest
{
    Task<Result<Guid>> IngestAsync(Stream content, long? declaredLength, Guid ownerId, CancellationToken ct);
}

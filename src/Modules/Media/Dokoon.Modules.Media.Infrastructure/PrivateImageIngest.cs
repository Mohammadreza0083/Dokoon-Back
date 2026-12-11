// TDD skeleton (E5)
using Dokoon.Modules.Media.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Media.Infrastructure;

internal sealed class PrivateImageIngest : IPrivateImageIngest
{

    public Task<Result<Guid>> IngestAsync(Stream content, long? declaredLength, Guid ownerId, CancellationToken ct)
        => throw new NotImplementedException();
}

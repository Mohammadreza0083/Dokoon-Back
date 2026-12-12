using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Media.Domain;

namespace Dokoon.Modules.Media.Tests.Contracts;

public sealed class MediaLimitsTests
{
    /// <summary>
    /// The contracts assembly cannot reference the Media policy, so this test keeps the duplicated
    /// constant honest: an endpoint that sizes its body from IPrivateImageIngest.MaxBytes must match
    /// what the upload pipeline actually accepts.
    /// </summary>
    [Fact]
    public void The_private_ingest_limit_is_the_upload_limit()
        => IPrivateImageIngest.MaxBytes.ShouldBe(MediaPolicy.MaxBytes);
}

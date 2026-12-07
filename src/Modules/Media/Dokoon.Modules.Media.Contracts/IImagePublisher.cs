// TDD skeleton (E4): signatures only; ImagePublisherTests define the behavior.
namespace Dokoon.Modules.Media.Contracts;

/// <summary>Public, unsigned and stable URLs of the three WebP sizes (longest edge 256, 640, 1280).</summary>
public sealed record PublishedImage(Uri Small, Uri Medium, Uri Large);

/// <summary>
/// B-26 (L5): makes an owner's private upload public in three WebP sizes under the <c>public/</c> prefix,
/// with an unguessable key, no metadata and no upscaling. Running it again for the same upload returns the
/// same URLs. Null for an unknown upload or someone else's.
/// </summary>
public interface IImagePublisher
{
    public static readonly IReadOnlyList<int> Edges = [256, 640, 1280];

    Task<PublishedImage?> PublishAsync(Guid uploadId, Guid ownerId, CancellationToken ct);
}

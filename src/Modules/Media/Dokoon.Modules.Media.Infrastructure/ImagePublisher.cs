// TDD skeleton (E4): signatures only; ImagePublisherTests define the behavior.
using Dokoon.Modules.Media.Application.Abstractions;
using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Media.Infrastructure.Persistence;

namespace Dokoon.Modules.Media.Infrastructure;

/// <summary>See <see cref="IImagePublisher"/>. Keys: <c>public/{uploadId:N}-{random}/{edge}.webp</c> or similar.</summary>
public sealed class ImagePublisher(MediaDbContext db, IObjectStorage storage) : IImagePublisher
{
    public Task<PublishedImage?> PublishAsync(Guid uploadId, Guid ownerId, CancellationToken ct) => throw new NotImplementedException();

    internal MediaDbContext Db => db;

    internal IObjectStorage Storage => storage;
}

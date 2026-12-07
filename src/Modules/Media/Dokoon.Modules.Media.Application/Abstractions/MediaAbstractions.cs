using Dokoon.Modules.Media.Domain;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Media.Application.Abstractions;

/// <summary>The re-encoded image: no metadata survives (EXIF, GPS, comments, ICC beyond sRGB).</summary>
public sealed record ProcessedImage(byte[] Bytes, ImageFormat Format, int Width, int Height);

public interface IImageProcessor
{
    /// <summary>
    /// Decodes and re-encodes in the same format. Refuses an image whose header declares more than
    /// <see cref="MediaPolicy.MaxPixels"/> before decoding pixels; scales the longest edge down to
    /// <see cref="MediaPolicy.MaxEdge"/>. Failure: <see cref="MediaErrors.InvalidImage"/>.
    /// </summary>
    ValueTask<Result<ProcessedImage>> ReencodeAsync(byte[] input, ImageFormat format, CancellationToken ct);
}

/// <summary>An object as listed by the storage.</summary>
public sealed record StoredObject(string Key, DateTimeOffset LastModified);

/// <summary>S3-compatible object storage (SeaweedFS). Objects are private.</summary>
public interface IObjectStorage
{
    Task PutAsync(string key, byte[] content, string contentType, CancellationToken ct);

    /// <summary>Creates the bucket when missing; safe to call many times (E3 T6: at start-up, not only on first put).</summary>
    Task EnsureBucketAsync(CancellationToken ct);

    /// <summary>Every object under <paramref name="prefix"/>, page by page.</summary>
    IAsyncEnumerable<StoredObject> ListAsync(string prefix, CancellationToken ct);

    /// <summary>Deletes one object; a missing object is not an error.</summary>
    Task DeleteAsync(string key, CancellationToken ct);

    /// <summary>A GET URL on the public endpoint, valid for <paramref name="lifetime"/>.</summary>
    Uri SignedGetUrl(string key, TimeSpan lifetime);

    /// <summary>B-26: the object's bytes, or null when it does not exist.</summary>
    Task<byte[]?> GetAsync(string key, CancellationToken ct);

    /// <summary>B-26: unsigned URL on the public endpoint; only keys under <c>public/</c> are readable that way.</summary>
    Uri PublicUrl(string key);
}

public interface IUploadRepository
{
    /// <summary>Inserts and saves at once: the upload command runs without a unit of work.</summary>
    Task AddAsync(Upload upload, CancellationToken ct);
    Task<Upload?> GetOwnedAsync(Guid uploadId, Guid ownerId, CancellationToken ct);

    /// <summary>The subset of <paramref name="storageKeys"/> that has an upload row (orphan cleanup, E3 T6).</summary>
    Task<IReadOnlySet<string>> ExistingKeysAsync(IReadOnlyCollection<string> storageKeys, CancellationToken ct);
}

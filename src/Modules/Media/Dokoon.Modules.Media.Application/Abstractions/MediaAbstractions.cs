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

/// <summary>S3-compatible object storage (SeaweedFS). Objects are private.</summary>
public interface IObjectStorage
{
    Task PutAsync(string key, byte[] content, string contentType, CancellationToken ct);

    /// <summary>A GET URL on the public endpoint, valid for <paramref name="lifetime"/>.</summary>
    Uri SignedGetUrl(string key, TimeSpan lifetime);
}

public interface IUploadRepository
{
    /// <summary>Inserts and saves at once: the upload command runs without a unit of work.</summary>
    Task AddAsync(Upload upload, CancellationToken ct);
    Task<Upload?> GetOwnedAsync(Guid uploadId, Guid ownerId, CancellationToken ct);
}

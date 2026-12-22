using Dokoon.Modules.Media.Application.Abstractions;
using Dokoon.Modules.Media.Domain;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Media.Application.UploadImage;

/// <summary>
/// The one pipeline for stored private images: size limit, magic-byte sniffing, re-encode, store, record.
/// Both POST /uploads and the partner-document ingest of other modules use it, so the rules cannot drift.
/// </summary>
public static class ImageIngestion
{
    public static async Task<Result<Upload>> IngestAsync(
        Stream content,
        long? declaredLength,
        Guid ownerId,
        IImageProcessor images,
        IObjectStorage storage,
        IUploadRepository uploads,
        TimeProvider clock,
        CancellationToken ct, bool forTicket = false)
    {
        // The declared length is checked first, but never trusted: the read below is capped too.
        if (declaredLength > MediaPolicy.MaxBytes)
        {
            return MediaErrors.TooLarge;
        }

        var bytes = await ReadCappedAsync(content, ct);
        if (bytes is null)
        {
            return MediaErrors.TooLarge;
        }

        var format = ImageSniffer.Detect(bytes.AsSpan(0, Math.Min(bytes.Length, ImageSniffer.HeaderLength)));
        if (format is null)
        {
            return MediaErrors.TypeNotAllowed;
        }

        var processed = await images.ReencodeAsync(bytes, format.Value, ct);
        if (processed.IsFailure)
        {
            return processed.Error;
        }

        var image = processed.Value;
        var upload = Upload.Create(ownerId, image.Format, image.Bytes.LongLength, image.Width, image.Height, clock.GetUtcNow(), forTicket);

        // Stored first, recorded second (one atomic insert, no open transaction during the slow work above): a failed
        // save leaves an unreferenced object (cleanup job), never a row that points at nothing.
        await storage.PutAsync(upload.StorageKey, image.Bytes, image.Format.ContentType(), ct);
        await uploads.AddAsync(upload, ct);

        return upload;
    }

    /// <returns>The content, or null when it is longer than <see cref="MediaPolicy.MaxBytes"/>.</returns>
    private static async Task<byte[]?> ReadCappedAsync(Stream content, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81_920];
        int read;
        while ((read = await content.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > MediaPolicy.MaxBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}

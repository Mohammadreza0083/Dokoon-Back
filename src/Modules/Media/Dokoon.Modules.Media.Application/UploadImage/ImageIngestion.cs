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
        CancellationToken ct, bool forTicket = false, bool forBanner = false)
    {
        var maxBytes = forBanner ? MediaPolicy.MaxBannerBytes : MediaPolicy.MaxBytes;
        var tooLarge = forBanner ? MediaErrors.BannerTooLarge : MediaErrors.TooLarge;

        // The declared length is checked first, but never trusted: the read below is capped too.
        if (declaredLength > maxBytes)
        {
            return tooLarge;
        }

        var bytes = await ReadCappedAsync(content, maxBytes, ct);
        if (bytes is null)
        {
            return tooLarge;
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
        if (forBanner && Math.Abs((long)image.Width - 3L * image.Height) * 100L > 6L * image.Height)
        {
            return MediaErrors.BannerRatio;
        }

        var upload = Upload.Create(ownerId, image.Format, image.Bytes.LongLength, image.Width, image.Height, clock.GetUtcNow(),
            forTicket, forBanner);

        // Stored first, recorded second (one atomic insert, no open transaction during the slow work above): a failed
        // save leaves an unreferenced object (cleanup job), never a row that points at nothing.
        await storage.PutAsync(upload.StorageKey, image.Bytes, image.Format.ContentType(), ct);
        await uploads.AddAsync(upload, ct);

        return upload;
    }

    /// <returns>The content, or null when it exceeds this upload's byte limit.</returns>
    private static async Task<byte[]?> ReadCappedAsync(Stream content, long maxBytes, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81_920];
        int read;
        while ((read = await content.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > maxBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}

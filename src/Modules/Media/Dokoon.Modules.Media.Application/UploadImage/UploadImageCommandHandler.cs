using Dokoon.Modules.Media.Application.Abstractions;
using Dokoon.Modules.Media.Domain;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Media.Application.UploadImage;

/// <summary>size ← sniff ← re-encode ← store ← record ← signed URL. Nothing is stored for a refused file.</summary>
public sealed class UploadImageCommandHandler(
    IImageProcessor images, IObjectStorage storage, IUploadRepository uploads, TimeProvider clock)
    : ICommandHandler<UploadImageCommand, Result<UploadedImage>>
{
    public async ValueTask<Result<UploadedImage>> Handle(UploadImageCommand command, CancellationToken cancellationToken)
    {
        // The declared length is checked first, but never trusted: the read below is capped too.
        if (command.DeclaredLength > MediaPolicy.MaxBytes)
        {
            return MediaErrors.TooLarge;
        }

        var bytes = await ReadCappedAsync(command.Content, cancellationToken);
        if (bytes is null)
        {
            return MediaErrors.TooLarge;
        }

        var format = ImageSniffer.Detect(bytes.AsSpan(0, Math.Min(bytes.Length, ImageSniffer.HeaderLength)));
        if (format is null)
        {
            return MediaErrors.TypeNotAllowed;
        }

        var processed = await images.ReencodeAsync(bytes, format.Value, cancellationToken);
        if (processed.IsFailure)
        {
            return processed.Error;
        }

        var image = processed.Value;
        var upload = Upload.Create(command.OwnerId, image.Format, image.Bytes.LongLength, image.Width, image.Height, clock.GetUtcNow());

        // Stored first, recorded second (one atomic insert, no open transaction during the slow work above): a failed
        // save leaves an unreferenced object (cleanup job), never a row
        // that points at nothing.
        await storage.PutAsync(upload.StorageKey, image.Bytes, image.Format.ContentType(), cancellationToken);
        await uploads.AddAsync(upload, cancellationToken);

        return new UploadedImage(upload.Id.ToString(), storage.SignedGetUrl(upload.StorageKey, MediaPolicy.SignedUrlLifetime).ToString());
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

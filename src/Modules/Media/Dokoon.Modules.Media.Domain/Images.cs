using Dokoon.SharedKernel;

namespace Dokoon.Modules.Media.Domain;

/// <summary>The only formats accepted: jpeg, png and webp, as the contract says.</summary>
public enum ImageFormat { Jpeg, Png, Webp }

public static class ImageFormats
{
    public static string ContentType(this ImageFormat format) => format switch
    {
        ImageFormat.Jpeg => "image/jpeg",
        ImageFormat.Png => "image/png",
        ImageFormat.Webp => "image/webp",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown format."),
    };

    public static string Extension(this ImageFormat format) => format switch
    {
        ImageFormat.Jpeg => "jpg",
        ImageFormat.Png => "png",
        ImageFormat.Webp => "webp",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown format."),
    };
}

/// <summary>
/// Recognizes a format from its first bytes (magic numbers), never from a file name or a declared
/// Content-Type. Needs at most 12 bytes.
/// </summary>
public static class ImageSniffer
{
    public const int HeaderLength = 12;

    /// <returns>The format, or null for anything else (gif, svg, html, a truncated header...).</returns>
    public static ImageFormat? Detect(ReadOnlySpan<byte> header) => throw new NotImplementedException();
}

public static class MediaPolicy
{
    /// <summary>5 MB, as the contract says.</summary>
    public const long MaxBytes = 5 * 1024 * 1024;

    /// <summary>Decompression-bomb guard: width x height of the input.</summary>
    public const long MaxPixels = 40_000_000;

    /// <summary>Longer images are scaled down so their longest edge is this long.</summary>
    public const int MaxEdge = 2048;

    public static readonly TimeSpan SignedUrlLifetime = TimeSpan.FromMinutes(10);
}

public static class MediaErrors
{
    public static readonly Error TooLarge = new("UPLOAD_TOO_LARGE", "The file is larger than 5 MB.", ErrorKind.Validation);
    public static readonly Error TypeNotAllowed = new("UPLOAD_TYPE_NOT_ALLOWED", "Only JPEG, PNG and WebP images are accepted.", ErrorKind.Validation);
    public static readonly Error InvalidImage = new("UPLOAD_INVALID_IMAGE", "The image could not be read.", ErrorKind.Validation);
}

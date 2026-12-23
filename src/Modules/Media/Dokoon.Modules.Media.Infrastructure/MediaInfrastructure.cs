using System.Runtime.CompilerServices;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Dokoon.Modules.Media.Application.Abstractions;
using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Media.Domain;
using Dokoon.Modules.Media.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace Dokoon.Modules.Media.Infrastructure;

/// <summary>Section "Storage". PublicEndpoint is what clients reach (signed URLs); Endpoint is internal.</summary>
public sealed class MediaStorageOptions
{
    public string? Endpoint { get; set; }
    public string? PublicEndpoint { get; set; }
    public string? AccessKey { get; set; }
    public string? SecretKey { get; set; }
    public string? Bucket { get; set; }
}

/// <summary>SkiaSharp (MIT). Re-encoding drops every metadata block.</summary>
public sealed class SkiaImageProcessor : IImageProcessor
{
    private const int JpegQuality = 85;
    private const int WebpQuality = 80;

    public ValueTask<Result<ProcessedImage>> ReencodeAsync(byte[] input, ImageFormat format, CancellationToken ct)
        => ValueTask.FromResult(Reencode(input, format));

    /// <summary>The size to decode at: the smallest size the codec offers that still covers <see cref="MediaPolicy.MaxEdge"/>.</summary>
    /// <param name="full">The image's own size.</param>
    /// <param name="supported">The codec's closest supported size for a scale (SKCodec.GetScaledDimensions).</param>
    public static SKSizeI DecodeSize(SKSizeI full, Func<float, SKSizeI> supported)
    {
        ArgumentNullException.ThrowIfNull(supported);
        var longest = Math.Max(full.Width, full.Height);
        if (longest <= MediaPolicy.MaxEdge)
        {
            return full;
        }

        // Ask for the exact scale; codecs answer with their nearest step (JPEG: eighths, WebP: any).
        var offered = supported((float)MediaPolicy.MaxEdge / longest);
        var covers = Math.Max(offered.Width, offered.Height) >= MediaPolicy.MaxEdge;
        var smaller = offered.Width < full.Width && offered.Height < full.Height;
        return covers && smaller ? offered : full;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822", Justification = "Instance API: the processor is injected and decorated.")]
    public Result<ProcessedImage> Reencode(byte[] input, ImageFormat format)
    {
        ArgumentNullException.ThrowIfNull(input);
        using var stream = new SKMemoryStream(input);
        using var codec = SKCodec.Create(stream);
        if (codec is null || codec.EncodedFormat != ToSkia(format))
        {
            return MediaErrors.InvalidImage;
        }

        // Decompression bomb guard: the header's size, before a single pixel is decoded.
        var info = codec.Info;
        if (info.Width <= 0 || info.Height <= 0 || (long)info.Width * info.Height > MediaPolicy.MaxPixels)
        {
            return MediaErrors.InvalidImage;
        }

        // Decode near the final size (JPEG in eighths, WebP freely): a 40 MP image never lands in memory at full size.
        var size = DecodeSize(new SKSizeI(info.Width, info.Height), codec.GetScaledDimensions);
        var alpha = format == ImageFormat.Jpeg ? SKAlphaType.Opaque : SKAlphaType.Premul;
        using var decoded = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, alpha));
        if (codec.GetPixels(decoded.Info, decoded.GetPixels()) != SKCodecResult.Success)
        {
            return MediaErrors.InvalidImage; // truncated or corrupt: a partial decode is refused
        }

        // EXIF is dropped below, so its orientation is applied to the pixels first. Each step allocates only
        // when it changes something.
        using var rotated = Orient(decoded, codec.EncodedOrigin);
        var upright = rotated ?? decoded;
        using var resized = Shrink(upright);
        var sized = resized ?? upright;
        using var image = SKImage.FromBitmap(sized);
        using var data = image.Encode(ToSkia(format), format switch
        {
            ImageFormat.Jpeg => JpegQuality,
            ImageFormat.Webp => WebpQuality,
            _ => 100,
        });

        return data is null
            ? MediaErrors.InvalidImage
            : new ProcessedImage(data.ToArray(), format, sized.Width, sized.Height);
    }

    private static SKEncodedImageFormat ToSkia(ImageFormat format) => format switch
    {
        ImageFormat.Jpeg => SKEncodedImageFormat.Jpeg,
        ImageFormat.Png => SKEncodedImageFormat.Png,
        ImageFormat.Webp => SKEncodedImageFormat.Webp,
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown format."),
    };

    internal static byte[][]? PublicVariants(byte[] source, IReadOnlyList<int> edges)
    {
        using var stream = new SKMemoryStream(source);
        using var codec = SKCodec.Create(stream);
        if (codec is null || codec.Info.Width <= 0 || codec.Info.Height <= 0
            || (long)codec.Info.Width * codec.Info.Height > MediaPolicy.MaxPixels)
        {
            return null;
        }

        var size = DecodeSize(new SKSizeI(codec.Info.Width, codec.Info.Height), codec.GetScaledDimensions);
        using var decoded = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        if (codec.GetPixels(decoded.Info, decoded.GetPixels()) != SKCodecResult.Success)
        {
            return null;
        }

        using var oriented = Orient(decoded, codec.EncodedOrigin);
        var upright = oriented ?? decoded;
        var output = new byte[edges.Count][];
        for (var index = 0; index < edges.Count; index++)
        {
            using var resized = Shrink(upright, edges[index]);
            using var image = SKImage.FromBitmap(resized ?? upright);
            using var encoded = image.Encode(SKEncodedImageFormat.Webp, WebpQuality);
            if (encoded is null)
            {
                return null;
            }

            output[index] = encoded.ToArray();
        }

        return output;
    }

    /// <summary>A new bitmap turned upright, or null when it already is.</summary>
    private static SKBitmap? Orient(SKBitmap source, SKEncodedOrigin origin)
    {
        var (degrees, mirror) = origin switch
        {
            SKEncodedOrigin.TopRight => (0, true),
            SKEncodedOrigin.BottomRight => (180, false),
            SKEncodedOrigin.BottomLeft => (180, true),
            SKEncodedOrigin.LeftTop => (270, true),
            SKEncodedOrigin.RightTop => (90, false),
            SKEncodedOrigin.RightBottom => (90, true),
            SKEncodedOrigin.LeftBottom => (270, false),
            _ => (0, false),
        };
        if (degrees == 0 && !mirror)
        {
            return null;
        }

        var swap = degrees is 90 or 270;
        var rotated = new SKBitmap(swap ? source.Height : source.Width, swap ? source.Width : source.Height, source.ColorType, source.AlphaType);
        using var canvas = new SKCanvas(rotated);
        canvas.Translate(rotated.Width / 2f, rotated.Height / 2f);
        canvas.RotateDegrees(degrees);
        if (mirror) canvas.Scale(-1, 1);
        canvas.Translate(-source.Width / 2f, -source.Height / 2f);
        using var image = SKImage.FromBitmap(source);
        canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Linear));
        return rotated;
    }

    /// <summary>A new bitmap with the longest edge at <see cref="MediaPolicy.MaxEdge"/>, or null when it already fits.</summary>
    private static SKBitmap? Shrink(SKBitmap source, int maxEdge = MediaPolicy.MaxEdge)
    {
        var longest = Math.Max(source.Width, source.Height);
        if (longest <= maxEdge)
        {
            return null;
        }

        var scale = (double)maxEdge / longest;
        var width = Math.Max(1, (int)Math.Round(source.Width * scale));
        var height = Math.Max(1, (int)Math.Round(source.Height * scale));
        return source.Resize(new SKImageInfo(width, height, source.ColorType, source.AlphaType), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear))
               ?? throw new InvalidOperationException("Resizing failed.");
    }
}

/// <summary>AWSSDK.S3 (Apache-2.0) with path-style addressing against SeaweedFS. Creates the bucket if missing.</summary>
public sealed class S3ObjectStorage : IObjectStorage, IDisposable
{
    // SDK clocks truncate the remaining seconds; a half-second margin keeps X-Amz-Expires at the full lifetime.
    private static readonly TimeSpan ExpiryMargin = TimeSpan.FromMilliseconds(500);

    private readonly AmazonS3Client _client;
    private readonly AmazonS3Client _signer;
    private readonly Uri _publicEndpoint;
    private readonly string _bucket;
    private readonly TimeProvider _clock;
    private volatile bool _bucketReady;

    public S3ObjectStorage(MediaStorageOptions options, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        _bucket = options.Bucket ?? throw new ArgumentException("Storage:Bucket is required.", nameof(options));
        _publicEndpoint = new Uri(options.PublicEndpoint ?? options.Endpoint ?? throw new ArgumentException("Storage:Endpoint is required.", nameof(options)));
        _clock = clock ?? TimeProvider.System;

        var credentials = new BasicAWSCredentials(options.AccessKey, options.SecretKey);
        _client = new AmazonS3Client(credentials, Config(options.Endpoint!));
        // Signed URLs carry the host they were signed for, so the public endpoint gets its own signer.
        _signer = new AmazonS3Client(credentials, Config(_publicEndpoint.ToString()));
    }

    private static AmazonS3Config Config(string endpoint) => new()
    {
        ServiceURL = endpoint,
        ForcePathStyle = true,
        AuthenticationRegion = "us-east-1",
        // A hung storage call must not hold a request (and its upload slot) for the SDK default of minutes.
        Timeout = TimeSpan.FromSeconds(15),
        MaxErrorRetry = 2,
        // SeaweedFS does not take the SDK's default streaming checksums.
        RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
        ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
    };

    public async Task PutAsync(string key, byte[] content, string contentType, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(content);
        await EnsureBucketAsync(ct);
        using var body = new MemoryStream(content, writable: false);
        await _client.PutObjectAsync(new PutObjectRequest
        {
            BucketName = _bucket,
            Key = key,
            InputStream = body,
            ContentType = contentType,
            UseChunkEncoding = false,
            AutoCloseStream = false,
        }, ct);
    }

    public Uri SignedGetUrl(string key, TimeSpan lifetime)
    {
        var url = _signer.GetPreSignedURL(new GetPreSignedUrlRequest
        {
            BucketName = _bucket,
            Key = key,
            Verb = HttpVerb.GET,
            Expires = _clock.GetUtcNow().UtcDateTime + lifetime + ExpiryMargin,
            Protocol = _publicEndpoint.Scheme == Uri.UriSchemeHttps ? Protocol.HTTPS : Protocol.HTTP,
        });
        return new Uri(url);
    }

    public async Task EnsureBucketAsync(CancellationToken ct)
    {
        if (_bucketReady)
        {
            return;
        }

        try
        {
            await _client.PutBucketAsync(new PutBucketRequest { BucketName = _bucket }, ct);
        }
        catch (AmazonS3Exception ex) when (ex.ErrorCode is "BucketAlreadyOwnedByYou" or "BucketAlreadyExists")
        {
            // Already there: nothing to do.
        }

        _bucketReady = true;
    }

    /// <summary>ListObjectsV2 with continuation tokens. E3 T6.</summary>
    public async IAsyncEnumerable<StoredObject> ListAsync(string prefix, [EnumeratorCancellation] CancellationToken ct)
    {
        await EnsureBucketAsync(ct);
        var request = new ListObjectsV2Request { BucketName = _bucket, Prefix = prefix };
        do
        {
            var page = await _client.ListObjectsV2Async(request, ct);
            foreach (var item in page.S3Objects ?? [])
            {
                if (item.LastModified is { } modified)
                {
                    yield return new StoredObject(item.Key, new DateTimeOffset(modified.ToUniversalTime()));
                }
            }

            request.ContinuationToken = page.IsTruncated == true ? page.NextContinuationToken : null;
        }
        while (request.ContinuationToken is not null);
    }

    /// <summary>E3 T6.</summary>
    public Task DeleteAsync(string key, CancellationToken ct) => _client.DeleteObjectAsync(_bucket, key, ct);

    public async Task<byte[]?> GetAsync(string key, CancellationToken ct)
    {
        const int maxStoredBytes = 32 * 1024 * 1024;
        try
        {
            using var response = await _client.GetObjectAsync(_bucket, key, ct);
            if (response.Headers.ContentLength > maxStoredBytes)
            {
                return null;
            }

            using var bytes = new MemoryStream();
            var buffer = new byte[81920];
            int size;
            while ((size = await response.ResponseStream.ReadAsync(buffer, ct)) > 0)
            {
                if (bytes.Length + size > maxStoredBytes)
                {
                    return null;
                }

                bytes.Write(buffer.AsSpan(0, size));
            }

            return bytes.ToArray();
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public Uri PublicUrl(string key)
        => new(_publicEndpoint, "/" + Uri.EscapeDataString(_bucket) + "/" + string.Join('/', key.Split('/').Select(Uri.EscapeDataString)));

    public void Dispose()
    {
        _client.Dispose();
        _signer.Dispose();
    }
}


public sealed class UploadRepository(MediaDbContext db, IObjectStorage storage) : IUploadRepository, IUploadQuery
{
    public async Task AddAsync(Upload upload, CancellationToken ct)
    {
        db.Uploads.Add(upload);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The owner is part of the query: someone else's id finds nothing (IDOR).</summary>
    public Task<Upload?> GetOwnedAsync(Guid uploadId, Guid ownerId, CancellationToken ct)
        => db.Uploads.FirstOrDefaultAsync(u => u.Id == uploadId && u.OwnerId == ownerId, ct);

    async Task<UploadInfo?> IUploadQuery.GetOwnedAsync(Guid uploadId, Guid ownerId, CancellationToken ct)
    {
        var upload = await db.Uploads.AsNoTracking().FirstOrDefaultAsync(u => u.Id == uploadId && u.OwnerId == ownerId, ct);
        return upload is null ? null : new UploadInfo(upload.Id, upload.StorageKey, upload.Format.ContentType(), upload.SizeBytes, upload.ForTicket);
    }

    /// <summary>E3 T6: owner-scoped like <see cref="GetOwnedAsync"/>, signed for <see cref="MediaPolicy.SignedUrlLifetime"/>.</summary>
    public async Task<Uri?> SignedUrlAsync(Guid uploadId, Guid ownerId, CancellationToken ct)
    {
        var key = await db.Uploads.AsNoTracking().Where(row => row.Id == uploadId && row.OwnerId == ownerId)
            .Select(row => row.StorageKey).FirstOrDefaultAsync(ct);
        return key is null ? null : storage.SignedGetUrl(key, MediaPolicy.SignedUrlLifetime);
    }

    /// <summary>E3 T6.</summary>
    public async Task<IReadOnlySet<string>> ExistingKeysAsync(IReadOnlyCollection<string> storageKeys, CancellationToken ct)
    {
        var keys = await db.Uploads.AsNoTracking().Where(row => storageKeys.Contains(row.StorageKey))
            .Select(row => row.StorageKey).ToListAsync(ct);
        return keys.ToHashSet(StringComparer.Ordinal);
    }
}

using Dokoon.Modules.Media.Application.Abstractions;
using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Media.Domain;
using Dokoon.Modules.Media.Infrastructure.Persistence;
using Dokoon.SharedKernel;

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
    public Result<ProcessedImage> Reencode(byte[] input, ImageFormat format) => throw new NotImplementedException();
}

/// <summary>AWSSDK.S3 (Apache-2.0) with path-style addressing against SeaweedFS. Creates the bucket if missing.</summary>
#pragma warning disable CS9113 // red phase: removed with the implementation
public sealed class S3ObjectStorage(MediaStorageOptions options) : IObjectStorage
{
    public Task PutAsync(string key, byte[] content, string contentType, CancellationToken ct) => throw new NotImplementedException();

    public Uri SignedGetUrl(string key, TimeSpan lifetime) => throw new NotImplementedException();
}

public sealed class UploadRepository(MediaDbContext db) : IUploadRepository, IUploadQuery
{
    public void Add(Upload upload) => throw new NotImplementedException();

    public Task<Upload?> GetOwnedAsync(Guid uploadId, Guid ownerId, CancellationToken ct) => throw new NotImplementedException();

    Task<UploadInfo?> IUploadQuery.GetOwnedAsync(Guid uploadId, Guid ownerId, CancellationToken ct) => throw new NotImplementedException();
}

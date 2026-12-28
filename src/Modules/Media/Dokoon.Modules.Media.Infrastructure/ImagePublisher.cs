using System.Security.Cryptography;
using Dokoon.Modules.Media.Application.Abstractions;
using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Media.Domain;
using Dokoon.Modules.Media.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Media.Infrastructure;

/// <summary>See <see cref="IImagePublisher"/>. Keys: <c>public/{uploadId:N}-{random}/{edge}.webp</c> or similar.</summary>
public sealed class ImagePublisher(MediaDbContext db, IObjectStorage storage) : IImagePublisher, IBannerImagePublisher
{
    private static readonly SemaphoreSlim DecoderSlots = new(MediaPolicy.MaxConcurrentDecodes);

    public Task<PublishedImage?> PublishAsync(Guid uploadId, Guid ownerId, CancellationToken ct)
        => PublishOwnedAsync(uploadId, ownerId, forBanner: false, ct);

    public Task<PublishedImage?> PublishBannerAsync(Guid uploadId, Guid ownerId, CancellationToken ct)
        => PublishOwnedAsync(uploadId, ownerId, forBanner: true, ct);

    private async Task<PublishedImage?> PublishOwnedAsync(Guid uploadId, Guid ownerId, bool forBanner, CancellationToken ct)
    {
        var owned = db.Uploads.Where(u => u.Id == uploadId && u.OwnerId == ownerId);
        if (forBanner)
        {
            owned = owned.Where(upload => upload.ForBanner);
        }

        var upload = await owned.AsNoTracking().SingleOrDefaultAsync(ct);
        if (upload is null)
        {
            return null;
        }

        await DecoderSlots.WaitAsync(ct);
        byte[][]? variants;
        try
        {
            var source = await storage.GetAsync(upload.StorageKey, ct);
            variants = source is null ? null : SkiaImageProcessor.PublicVariants(source, IImagePublisher.Edges);
        }
        finally
        {
            DecoderSlots.Release();
        }

        if (variants is null)
        {
            return null;
        }

        var publicKey = upload.PublicImageKey;
        if (publicKey is null)
        {
            var candidate = RandomNumberGenerator.GetHexString(32, lowercase: true);
            await owned.Where(u => u.PublicImageKey == null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(u => u.PublicImageKey, candidate), ct);
            publicKey = await owned.Select(u => u.PublicImageKey).SingleOrDefaultAsync(ct);
            if (publicKey is null)
            {
                return null;
            }
        }

        var urls = new Uri[variants.Length];
        for (var index = 0; index < variants.Length; index++)
        {
            var key = FormattableString.Invariant($"public/{publicKey}/{IImagePublisher.Edges[index]}.webp");
            await storage.PutAsync(key, variants[index], "image/webp", ct);
            urls[index] = storage.PublicUrl(key);
        }

        return new PublishedImage(urls[0], urls[1], urls[2]);
    }
}

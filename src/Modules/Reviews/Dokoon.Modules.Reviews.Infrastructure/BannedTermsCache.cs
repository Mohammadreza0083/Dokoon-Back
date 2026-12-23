using Dokoon.Modules.Reviews.Application.Abstractions;
using Dokoon.Modules.Reviews.Domain;
using Dokoon.Modules.Reviews.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Dokoon.Modules.Reviews.Infrastructure;

public sealed class BannedTermsCache(ReviewsDbContext db, IMemoryCache cache) : IBannedTerms
{
    internal static readonly object CacheKey = new();

    public async Task<IReadOnlyCollection<string>> GetAsync(CancellationToken ct)
    {
        var terms = await cache.GetOrCreateAsync(CacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
            var stored = await db.BannedTerms.Select(term => term.Term).ToArrayAsync(ct);
            return stored.Select(ReviewTextNormalizer.Normalize).Where(term => term.Length > 0)
                .Distinct(StringComparer.Ordinal).ToArray();
        });

        return terms!;
    }
}

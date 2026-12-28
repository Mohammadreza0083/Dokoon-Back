using Dokoon.Modules.Reviews.Application.Abstractions;
using Dokoon.Modules.Reviews.Domain;
using Dokoon.Modules.Reviews.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Reviews.Infrastructure;

public sealed class BannedTermsReader(ReviewsDbContext db) : IBannedTerms
{
    public async Task<IReadOnlyCollection<string>> GetAsync(CancellationToken ct)
    {
        var stored = await db.BannedTerms.Select(term => term.Term).ToArrayAsync(ct);
        return stored.Select(ReviewTextNormalizer.Normalize).Where(term => term.Length > 0)
            .Distinct(StringComparer.Ordinal).ToArray();
    }
}

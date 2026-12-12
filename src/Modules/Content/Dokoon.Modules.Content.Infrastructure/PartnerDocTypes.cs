using Dokoon.Modules.Content.Contracts;
using Dokoon.Modules.Content.Domain;
using Dokoon.Modules.Content.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Content.Infrastructure;

/// <summary>
/// See <see cref="IPartnerDocTypes"/>: the active checklist of one partner kind, in display order.
/// The wire identifier stays the Guid id; the key is for seed, logs and tests.
/// </summary>
public sealed class PartnerDocTypes(ContentDbContext db) : IPartnerDocTypes
{
    public async Task<IReadOnlyList<PartnerDocType>> ActiveAsync(PartnerKind kind, CancellationToken ct)
    {
        var audience = kind switch
        {
            PartnerKind.Restaurant => PartnerAudience.Restaurant,
            PartnerKind.Courier => PartnerAudience.Courier,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown partner kind."),
        };

        return await db.DocTypes.AsNoTracking()
            .Where(type => type.Audience == audience && type.IsActive)
            .OrderBy(type => type.SortOrder).ThenBy(type => type.Id)
            .Select(type => new PartnerDocType(
                type.Id,
                type.Key,
                type.Label,
                type.Hint,
                type.Required,
                type.Stage == DocTypeStage.Registration ? "registration" : "later",
                type.Accept,
                type.MaxMb))
            .ToListAsync(ct);
    }
}

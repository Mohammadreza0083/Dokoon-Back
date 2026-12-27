using Dokoon.Modules.Content.Application.Abstractions;
using Dokoon.Modules.Content.Contracts;
using Dokoon.Modules.Content.Domain;
using Dokoon.Modules.Content.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Content.Infrastructure;

/// <summary>Active items only, sorted by the admin's order, filtered in the database.</summary>
public sealed class ContentReadStore(ContentDbContext db) : IContentReadStore, IRejectReasons, IPartnerTerms
{
    public async Task<AppConfigView?> GetAppConfigAsync(CancellationToken ct)
    {
        // One row by design; the newest wins if an admin tool ever leaves two (UUIDv7 ids sort by time).
        var config = await db.AppConfigs.AsNoTracking().OrderByDescending(c => c.Id).FirstOrDefaultAsync(ct);
        return config is null ? null : new AppConfigView(config.MinVersion, config.Maintenance, config.Maps, config.DefaultMap, config.Features);
    }

    public async Task<string?> GetCurrentVersionAsync(CancellationToken ct)
        => (await GetPublishedPageAsync(ContentKey.PartnerTerms, ct))?.Version;

    public async Task<PageView?> GetPublishedPageAsync(ContentKey key, CancellationToken ct)
        => await db.Pages.AsNoTracking()
            .Where(p => p.Key == key && p.PublishedAt != null)
            .OrderByDescending(p => p.PublishedAt)
            .Select(p => new PageView(p.Title, p.Body, p.Version))
            .FirstOrDefaultAsync(ct);

    public async Task<SupportInfoView> GetSupportInfoAsync(CancellationToken ct)
    {
        var contacts = await db.Contacts.AsNoTracking().OrderBy(c => c.SortOrder)
            .Select(c => new SupportContactView(c.Kind, c.Title, c.Value)).ToListAsync(ct);
        var faqs = await db.Faqs.AsNoTracking().Where(f => f.IsActive).OrderBy(f => f.SortOrder)
            .Select(f => new FaqView(f.Question, f.Answer)).ToListAsync(ct);
        var socials = await db.Socials.AsNoTracking().OrderBy(s => s.SortOrder)
            .Select(s => new SocialView(s.Title, s.Handle, s.Url)).ToListAsync(ct);
        return new SupportInfoView(contacts, faqs, socials);
    }

    public async Task<IReadOnlyList<DocTypeView>> ListDocTypesAsync(PartnerAudience audience, CancellationToken ct)
        => await db.DocTypes.AsNoTracking()
            .Where(d => d.Audience == audience && d.IsActive)
            .OrderBy(d => d.SortOrder).ThenBy(d => d.Label)
            .Select(d => new DocTypeView(d.Id, d.Label, d.Hint, d.Required, d.Accept, d.MaxMb))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<RejectReasonView>> ListRejectReasonsAsync(CancellationToken ct)
        => await db.RejectReasons.AsNoTracking()
            .Where(r => r.IsActive)
            .OrderBy(r => r.SortOrder).ThenBy(r => r.Label)
            .Select(r => new RejectReasonView(r.Id, r.Label))
            .ToListAsync(ct);

    public async Task<string?> LabelOfAsync(Guid id, CancellationToken ct)
        => await db.RejectReasons.AsNoTracking()
            .Where(r => r.Id == id && r.IsActive)
            .Select(r => r.Label)
            .SingleOrDefaultAsync(ct);
}

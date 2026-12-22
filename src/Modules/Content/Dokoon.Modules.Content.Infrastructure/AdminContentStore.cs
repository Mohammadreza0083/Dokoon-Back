using Dokoon.Modules.Content.Application.Abstractions;
using Dokoon.Modules.Content.Application.Admin;
using Dokoon.Modules.Content.Domain;
using Dokoon.Modules.Content.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Content.Infrastructure;

public sealed class AdminContentStore(ContentDbContext db) : IAdminContentStore
{
    // One transaction lock for the small global configuration lists and singleton.
    public Task LockAsync(CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({8127}, {1})", ct);

    public Task<AppConfig?> AppConfigAsync(CancellationToken ct)
        => db.AppConfigs.OrderByDescending(config => config.Id).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<ContentPage>> PagesAsync(ContentKey key, CancellationToken ct)
        => await db.Pages.Where(page => page.Key == key).OrderByDescending(page => page.Id).ToArrayAsync(ct);

    public async Task<IReadOnlyList<FaqView>> FaqsAsync(CancellationToken ct)
        => await db.Faqs.Where(faq => faq.IsActive).OrderBy(faq => faq.SortOrder).ThenBy(faq => faq.Id)
            .Select(faq => new FaqView(faq.Question, faq.Answer)).ToArrayAsync(ct);

    public async Task ReplaceFaqsAsync(IReadOnlyList<Faq> list, CancellationToken ct)
    {
        await db.Faqs.Where(faq => faq.IsActive).ExecuteDeleteAsync(ct);
        db.Faqs.AddRange(list);
    }

    public void Add(AppConfig config) => db.AppConfigs.Add(config);

    public void Add(ContentPage page) => db.Pages.Add(page);
}

using Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;
using Dokoon.Modules.Content.Domain;
using Dokoon.Modules.Content.Infrastructure;
using Dokoon.Modules.Content.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Content.IntegrationTests;

/// <summary>Real Postgres through the DML-only role. Lists are filtered and sorted in the database.</summary>
[Collection(nameof(PostgresCollection))]
public sealed class ContentPersistenceTests(PostgresFixture db) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await using var owner = ContentDbContext.Create(db.Owner);
        await owner.Database.MigrateAsync(Ct);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task SaveAsync(params object[] entities)
    {
        await using var context = ContentDbContext.Create(db.App);
        context.AddRange(entities);
        await context.SaveChangesAsync(Ct);
    }

    private static string Tag() => Guid.NewGuid().ToString("N")[..8];

    [Fact]
    public async Task Doc_types_are_per_audience_active_only_and_sorted()
    {
        var tag = Tag();
        var retired = DocType.Create(PartnerAudience.Courier, "retired-" + tag, null, false, ["image/png"], 5, -900);
        retired.Deactivate();
        await SaveAsync(
            DocType.Create(PartnerAudience.Courier, "second-" + tag, "hint", true, ["image/jpeg", "application/pdf"], 8, -800),
            DocType.Create(PartnerAudience.Courier, "first-" + tag, null, true, ["image/png"], 5, -999),
            DocType.Create(PartnerAudience.Restaurant, "restaurant-" + tag, null, true, ["image/png"], 5, -999),
            retired);

        await using var context = ContentDbContext.Create(db.App);
        var mine = (await new ContentReadStore(context).ListDocTypesAsync(PartnerAudience.Courier, Ct))
            .Where(d => d.Label.EndsWith(tag, StringComparison.Ordinal)).ToList();

        mine.Select(d => d.Label).ShouldBe(["first-" + tag, "second-" + tag]);
        mine[1].Accept.ShouldBe(["image/jpeg", "application/pdf"]);
        mine[1].MaxMb.ShouldBe(8);
        mine[1].Hint.ShouldBe("hint");
    }

    [Fact]
    public async Task Only_published_pages_are_read()
    {
        await using (var clean = ContentDbContext.Create(db.App))
        {
            await clean.Pages.Where(p => p.Key == ContentKey.About || p.Key == ContentKey.Privacy).ExecuteDeleteAsync(Ct);
        }

        var published = ContentPage.Draft(ContentKey.About, "About", "About body", "7");
        published.Publish(DateTimeOffset.UtcNow);
        await SaveAsync(published, ContentPage.Draft(ContentKey.Privacy, "Privacy", "draft", "1"));

        await using var context = ContentDbContext.Create(db.App);
        var store = new ContentReadStore(context);
        (await store.GetPublishedPageAsync(ContentKey.About, Ct)).ShouldBe(new Dokoon.Modules.Content.Application.Abstractions.PageView("About", "About body", "7"));
        (await store.GetPublishedPageAsync(ContentKey.Privacy, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task The_app_config_round_trips_maps_and_features()
    {
        await using (var clean = ContentDbContext.Create(db.App))
        {
            await clean.AppConfigs.ExecuteDeleteAsync(Ct);
        }

        await SaveAsync(AppConfig.Create("1.2.3", true, ["balad", "neshan"], "balad", new Dictionary<string, bool> { ["wallet"] = true, ["tips"] = false }));

        await using var context = ContentDbContext.Create(db.App);
        var view = await new ContentReadStore(context).GetAppConfigAsync(Ct);

        view.ShouldNotBeNull();
        view.MinVersion.ShouldBe("1.2.3");
        view.Maintenance.ShouldBeTrue();
        view.Maps.ShouldBe(["balad", "neshan"]);
        view.DefaultMap.ShouldBe("balad");
        view.Features.ShouldBe(new Dictionary<string, bool> { ["wallet"] = true, ["tips"] = false }, ignoreOrder: true);
    }

    [Fact]
    public async Task Support_info_lists_active_faqs_and_everything_sorted()
    {
        var tag = Tag();
        var oldFaq = Faq.Create("old-" + tag, "a", -1);
        oldFaq.Deactivate();
        await SaveAsync(
            Faq.Create("q2-" + tag, "a2", -500), Faq.Create("q1-" + tag, "a1", -600), oldFaq,
            SupportContact.Create("phone", "c-" + tag, "021", -600),
            SocialLink.Create("s-" + tag, "@dokoon", "https://instagram.com/dokoon", -600));

        await using var context = ContentDbContext.Create(db.App);
        var info = await new ContentReadStore(context).GetSupportInfoAsync(Ct);

        info.Faqs.Where(f => f.Question.EndsWith(tag, StringComparison.Ordinal)).Select(f => f.Question).ShouldBe(["q1-" + tag, "q2-" + tag]);
        info.Contacts.ShouldContain(c => c.Title == "c-" + tag && c.Kind == "phone");
        info.Socials.ShouldContain(s => s.Title == "s-" + tag && s.Url == "https://instagram.com/dokoon");
    }

    [Fact]
    public async Task Reject_reasons_are_active_only_and_sorted()
    {
        var tag = Tag();
        var gone = RejectReason.Create("gone-" + tag, -999);
        gone.Deactivate();
        await SaveAsync(RejectReason.Create("b-" + tag, -700), RejectReason.Create("a-" + tag, -800), gone);

        await using var context = ContentDbContext.Create(db.App);
        (await new ContentReadStore(context).ListRejectReasonsAsync(Ct))
            .Where(r => r.Label.EndsWith(tag, StringComparison.Ordinal)).Select(r => r.Label)
            .ShouldBe(["a-" + tag, "b-" + tag]);
    }
}

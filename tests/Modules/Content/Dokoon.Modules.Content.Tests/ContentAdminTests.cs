using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Content.Application.Abstractions;
using Dokoon.Modules.Content.Application.Admin;
using Dokoon.Modules.Content.Domain;

namespace Dokoon.Modules.Content.Tests;

public sealed class ContentAdminTests
{
    [Fact]
    public async Task City_admin_cannot_mutate_global_app_configuration()
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = Ids.New();
        var scopes = Substitute.For<IAdminCityScope>();
        scopes.GetAsync(actor, ct).Returns(new AdminCityScope(Ids.New()));
        var store = Substitute.For<IAdminContentStore>();
        var handler = new ContentAdminHandler(scopes, store, Substitute.For<IAppConfigDefaults>(), TimeProvider.System);

        var result = await handler.Handle(new ReplaceAdminAppConfigCommand(actor,
            new AdminAppConfig("2.0.0", true, ["neshan"], "neshan", new Dictionary<string, bool>())), ct);

        result.Error.ShouldBe(CommonErrors.Forbidden);
        store.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task Unpublishing_a_page_hides_older_published_versions_as_well()
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = Ids.New();
        var scopes = Substitute.For<IAdminCityScope>();
        scopes.GetAsync(actor, ct).Returns(new AdminCityScope(null));
        var store = Substitute.For<IAdminContentStore>();
        ContentKeys.TryParse("about", out var key).ShouldBeTrue();
        var earlier = ContentPage.Draft(key, "Earlier", "Older content", "1");
        var latest = ContentPage.Draft(key, "Latest", "Updated content", "2");
        earlier.Publish(TimeProvider.System.GetUtcNow());
        latest.Publish(TimeProvider.System.GetUtcNow());
        store.PagesAsync(key, ct).Returns((IReadOnlyList<ContentPage>)[latest, earlier]);
        var handler = new ContentAdminHandler(scopes, store, Substitute.For<IAppConfigDefaults>(), TimeProvider.System);

        var result = await handler.Handle(new ReplaceAdminContentPageCommand(actor, "about",
            new AdminContentPage("Draft", "A new body", false)), ct);

        result.Value.Published.ShouldBe(false);
        earlier.IsPublished.ShouldBeFalse();
        latest.IsPublished.ShouldBeFalse();
        latest.Title.ShouldBe("Draft");
    }
}

using Dokoon.Modules.Content.Application;
using Dokoon.Modules.Content.Application.Abstractions;
using Dokoon.Modules.Content.Domain;

namespace Dokoon.Modules.Content.Tests.Application;

public sealed class ContentQueryTests
{
    private static readonly AppConfigView Defaults = new("1.0.0", false, ["neshan", "balad"], "neshan", new Dictionary<string, bool>());
    private readonly IContentReadStore _store = Substitute.For<IContentReadStore>();
    private readonly IAppConfigDefaults _defaults = Substitute.For<IAppConfigDefaults>();

    public ContentQueryTests() => _defaults.Defaults.Returns(Defaults);

    [Fact]
    public async Task App_config_falls_back_to_the_defaults_before_the_admin_saves_one()
    {
        _store.GetAppConfigAsync(Arg.Any<CancellationToken>()).Returns((AppConfigView?)null);

        var result = await new GetAppConfigQueryHandler(_store, _defaults).Handle(new GetAppConfigQuery(), CancellationToken.None);

        result.Value.ShouldBe(Defaults);
    }

    [Fact]
    public async Task A_saved_app_config_wins_over_the_defaults()
    {
        var saved = new AppConfigView("2.0.0", true, ["balad"], "balad", new Dictionary<string, bool> { ["x"] = true });
        _store.GetAppConfigAsync(Arg.Any<CancellationToken>()).Returns(saved);

        (await new GetAppConfigQueryHandler(_store, _defaults).Handle(new GetAppConfigQuery(), CancellationToken.None)).Value.ShouldBe(saved);
    }

    [Fact]
    public async Task A_published_page_is_returned()
    {
        var page = new PageView("Terms", "body", "3");
        _store.GetPublishedPageAsync(ContentKey.Terms, Arg.Any<CancellationToken>()).Returns(page);

        (await new GetContentPageQueryHandler(_store).Handle(new GetContentPageQuery("terms"), CancellationToken.None)).Value.ShouldBe(page);
    }

    [Fact]
    public async Task An_unpublished_page_is_not_found()
    {
        _store.GetPublishedPageAsync(Arg.Any<ContentKey>(), Arg.Any<CancellationToken>()).Returns((PageView?)null);

        (await new GetContentPageQueryHandler(_store).Handle(new GetContentPageQuery("privacy"), CancellationToken.None))
            .Error.ShouldBe(CommonErrors.NotFound);
    }

    [Fact]
    public async Task Doc_types_are_asked_for_the_right_audience()
    {
        IReadOnlyList<DocTypeView> list = [new(Guid.CreateVersion7(), "Card", null, true, ["image/png"], 5)];
        _store.ListDocTypesAsync(PartnerAudience.Courier, Arg.Any<CancellationToken>()).Returns(list);

        (await new GetDocTypesQueryHandler(_store).Handle(new GetDocTypesQuery(PartnerAudience.Courier), CancellationToken.None)).Value.ShouldBe(list);
        await _store.DidNotReceive().ListDocTypesAsync(PartnerAudience.Restaurant, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Support_info_and_reject_reasons_pass_through()
    {
        var info = new SupportInfoView([new("phone", "Call", "021")], [new("Q", "A")], [new("Instagram", "@dokoon", "https://instagram.com/dokoon")]);
        IReadOnlyList<Dokoon.Modules.Content.Contracts.RejectReasonInfo> reasons = [new("closed", "Closed", "NONE", ["DELIVERY"])];
        var source = Substitute.For<Dokoon.Modules.Content.Contracts.IRejectReasons>();
        _store.GetSupportInfoAsync(Arg.Any<CancellationToken>()).Returns(info);
        source.ListAsync(Arg.Any<CancellationToken>()).Returns(reasons);

        var settings = Substitute.For<Dokoon.Modules.Content.Contracts.IPublicSupportSettings>();
        var options = new Dokoon.Modules.Content.Contracts.PublicSupportSettings(null, null, 17, new(3, 5242880, []));
        settings.GetAsync(Arg.Any<CancellationToken>()).Returns(options);
        var actual = (await new GetSupportInfoQueryHandler(_store, settings).Handle(new GetSupportInfoQuery(), CancellationToken.None)).Value;
        actual.ShouldBe(info with { Settings = options });
        (await new GetRejectReasonsQueryHandler(source).Handle(new GetRejectReasonsQuery(), CancellationToken.None)).Value.ShouldBe(reasons);
    }

    [Theory]
    [InlineData("about", true)]
    [InlineData("privacy", true)]
    [InlineData("faq", false)]
    [InlineData("", false)]
    [InlineData("TERMS", false)]
    public void Only_contract_page_keys_are_valid(string key, bool valid)
        => new GetContentPageQueryValidator().Validate(new GetContentPageQuery(key)).IsValid.ShouldBe(valid);

    [Fact]
    public void An_unknown_audience_is_invalid()
        => new GetDocTypesQueryValidator().Validate(new GetDocTypesQuery((PartnerAudience)9)).IsValid.ShouldBeFalse();
}

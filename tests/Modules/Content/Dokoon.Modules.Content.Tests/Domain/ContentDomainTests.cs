using Dokoon.Modules.Content.Domain;

namespace Dokoon.Modules.Content.Tests.Domain;

public sealed class AppConfigTests
{
    private static readonly Dictionary<string, bool> NoFeatures = [];

    [Fact]
    public void A_complete_configuration_is_kept_as_given()
    {
        var config = AppConfig.Create("1.4.0", false, ["neshan", "balad"], "balad", new Dictionary<string, bool> { ["wallet"] = true });

        config.MinVersion.ShouldBe("1.4.0");
        config.Maintenance.ShouldBeFalse();
        config.Maps.ShouldBe(["neshan", "balad"]);
        config.DefaultMap.ShouldBe("balad");
        config.Features["wallet"].ShouldBeTrue();
    }

    [Theory]
    [InlineData("1.4")]
    [InlineData("v1.4.0")]
    [InlineData("1.4.0-beta")]
    [InlineData("")]
    public void The_minimum_version_is_major_minor_patch(string version)
        => Should.Throw<ArgumentException>(() => AppConfig.Create(version, false, ["neshan"], "neshan", NoFeatures));

    [Fact]
    public void At_least_one_map_is_enabled()
        => Should.Throw<ArgumentException>(() => AppConfig.Create("1.0.0", false, [], "neshan", NoFeatures));

    [Fact]
    public void Only_known_maps_are_accepted()
        => Should.Throw<ArgumentException>(() => AppConfig.Create("1.0.0", false, ["google"], "google", NoFeatures));

    [Fact]
    public void The_default_map_must_be_enabled()
        => Should.Throw<ArgumentException>(() => AppConfig.Create("1.0.0", false, ["neshan"], "balad", NoFeatures));

    [Fact]
    public void Feature_names_are_bounded()
        => Should.Throw<ArgumentException>(() => AppConfig.Create("1.0.0", false, ["neshan"], "neshan",
            new Dictionary<string, bool> { [new string('f', 65)] = true }));
}

public sealed class ContentPageTests
{
    [Fact]
    public void A_draft_is_not_published_until_published()
    {
        var page = ContentPage.Draft(ContentKey.Terms, "Terms", "body", "2026-12");
        page.IsPublished.ShouldBeFalse();

        var now = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
        page.Publish(now);

        page.IsPublished.ShouldBeTrue();
        page.PublishedAt.ShouldBe(now);
    }

    [Theory]
    [InlineData("", "body", "1")]
    [InlineData("Title", "", "1")]
    [InlineData("Title", "body", "")]
    public void A_page_needs_a_title_a_body_and_a_version(string title, string body, string version)
        => Should.Throw<ArgumentException>(() => ContentPage.Draft(ContentKey.About, title, body, version));

    [Theory]
    [InlineData("about", ContentKey.About)]
    [InlineData("terms", ContentKey.Terms)]
    [InlineData("privacy", ContentKey.Privacy)]
    [InlineData("cookies", ContentKey.Cookies)]
    public void Wire_keys_parse(string value, ContentKey key)
    {
        ContentKeys.TryParse(value, out var parsed).ShouldBeTrue();
        parsed.ShouldBe(key);
    }

    [Theory]
    [InlineData("About")]
    [InlineData("faq")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("../terms")]
    public void Other_keys_do_not_parse(string? value) => ContentKeys.TryParse(value, out _).ShouldBeFalse();
}

public sealed class ListTests
{
    [Fact]
    public void A_doc_type_keeps_its_rules_and_starts_active()
    {
        var doc = DocType.Create(PartnerAudience.Restaurant, "License", "Front page", true, ["image/jpeg", "application/pdf"], 5, 1);

        doc.Audience.ShouldBe(PartnerAudience.Restaurant);
        doc.Accept.ShouldBe(["image/jpeg", "application/pdf"]);
        doc.MaxMb.ShouldBe(5);
        doc.IsActive.ShouldBeTrue();
    }

    [Theory]
    [InlineData("text/html", 5)]
    [InlineData("image/svg+xml", 5)]
    [InlineData("image/jpeg", 0)]
    [InlineData("image/jpeg", 21)]
    public void A_doc_type_refuses_unsafe_types_and_silly_sizes(string mime, int maxMb)
        => Should.Throw<ArgumentException>(() => DocType.Create(PartnerAudience.Courier, "Card", null, true, [mime], maxMb, 1));

    [Fact]
    public void A_doc_type_accepts_at_least_one_type()
        => Should.Throw<ArgumentException>(() => DocType.Create(PartnerAudience.Courier, "Card", null, true, [], 5, 1));

    [Fact]
    public void A_doc_type_needs_a_label()
        => Should.Throw<ArgumentException>(() => DocType.Create(PartnerAudience.Courier, " ", null, true, ["image/png"], 5, 1));

    [Theory]
    [InlineData("http://instagram.com/dokoon")]
    [InlineData("javascript:alert(1)")]
    [InlineData("instagram.com/dokoon")]
    public void A_social_link_must_be_https(string url)
        => Should.Throw<ArgumentException>(() => SocialLink.Create("Instagram", "@dokoon", url, 1));

    [Fact]
    public void An_https_social_link_is_kept()
        => SocialLink.Create("Instagram", "@dokoon", "https://instagram.com/dokoon", 1).Url.ShouldBe("https://instagram.com/dokoon");

    [Fact]
    public void A_reject_reason_needs_a_label_and_can_be_retired()
    {
        Should.Throw<ArgumentException>(() => RejectReason.Create("", 1));
        var reason = RejectReason.Create("Out of stock", 1);
        reason.IsActive.ShouldBeTrue();
        reason.Deactivate();
        reason.IsActive.ShouldBeFalse();
    }
}

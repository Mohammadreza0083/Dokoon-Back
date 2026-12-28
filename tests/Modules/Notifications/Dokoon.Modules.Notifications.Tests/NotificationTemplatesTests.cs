using System.Text.RegularExpressions;
using Dokoon.Modules.Notifications.Contracts;
using Dokoon.Modules.Notifications.Infrastructure;

namespace Dokoon.Modules.Notifications.Tests;

public sealed class NotificationTemplatesTests
{
    private readonly NotificationTemplates _templates = new();

    [Fact]
    public void Every_kind_has_a_title_and_body_with_known_placeholders()
    {
        NotificationKinds.All.ShouldContain("ticket_answered");
        NotificationKinds.All.Count.ShouldBe(14);
        foreach (var kind in NotificationKinds.All)
        {
            var template = _templates.Get(kind);
            string.IsNullOrWhiteSpace(template.Title).ShouldBeFalse();
            string.IsNullOrWhiteSpace(template.Body).ShouldBeFalse();
            foreach (Match match in Regex.Matches(template.Title + template.Body, @"\{([^{}]+)\}"))
            {
                match.Groups[1].Value.ShouldBeOneOf("number", "restaurant", "amount", "reason");
            }
        }
    }

    [Fact]
    public void Catalog_rejects_an_unknown_kind_even_when_all_required_kinds_are_present()
    {
        var templates = NotificationKinds.All.Select(_templates.Get)
            .Append(new NotificationTemplate("UNKNOWN_KIND", "Title", "Body"));

        Should.Throw<InvalidOperationException>(() => new NotificationTemplates(templates))
            .Message.ShouldContain("UNKNOWN_KIND");
    }

    [Theory]
    [InlineData("Title {unknown}", "Body")]
    [InlineData("Title", "Body {unknown}")]
    public void Catalog_rejects_unknown_placeholders(string title, string body)
    {
        var kind = NotificationKinds.All[0];
        var templates = NotificationKinds.All.Skip(1).Select(_templates.Get)
            .Prepend(new NotificationTemplate(kind, title, body));

        Should.Throw<InvalidOperationException>(() => new NotificationTemplates(templates))
            .Message.ShouldContain("unknown");
    }

    [Fact]
    public void Render_replaces_known_values_and_preserves_unknown_placeholders()
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal) { ["number"] = "9001" };
        _templates.Render("#{number}", values).ShouldBe("#9001");
        _templates.Render("{unknown}", values).ShouldBe("{unknown}");
    }
}

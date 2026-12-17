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
        NotificationKinds.All.Count.ShouldBe(12);
        foreach (var kind in NotificationKinds.All)
        {
            var template = _templates.Get(kind);
            string.IsNullOrWhiteSpace(template.Title).ShouldBeFalse();
            string.IsNullOrWhiteSpace(template.Body).ShouldBeFalse();
            foreach (Match match in Regex.Matches(template.Title + template.Body, @"\{([^{}]+)\}"))
            {
                match.Groups[1].Value.ShouldBeOneOf("number", "restaurant", "amount");
            }
        }
    }

    [Fact]
    public void Render_replaces_known_values_and_preserves_unknown_placeholders()
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal) { ["number"] = "9001" };
        _templates.Render("#{number}", values).ShouldBe("#9001");
        _templates.Render("{unknown}", values).ShouldBe("{unknown}");
    }
}

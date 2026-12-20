using Dokoon.Modules.Notifications.Contracts;
using Dokoon.Modules.Notifications.Infrastructure;

namespace Dokoon.Modules.Notifications.Tests;

public sealed class NotificationFactoryTests
{
    [Fact]
    public void Accepted_order_template_uses_the_order_number_and_restaurant()
    {
        var templates = new NotificationTemplates();
        var template = templates.Get(NotificationKinds.OrderAccepted);
        var values = new Dictionary<string, string> { ["number"] = "9001", ["restaurant"] = "R" };

        templates.Render(template.Title, values).ShouldContain("9001");
        templates.Render(template.Body, values).ShouldContain("R");
        Should.Throw<ArgumentException>(() => templates.Get("unknown"));
    }
}

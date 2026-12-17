using System.Text.Json;
using System.Text.RegularExpressions;
using Dokoon.Modules.Notifications.Contracts;

namespace Dokoon.Modules.Notifications.Infrastructure;

public sealed record NotificationTemplate(string Kind, string Title, string Body);

public interface INotificationTemplates
{
    NotificationTemplate Get(string kind);
    string Render(string text, IReadOnlyDictionary<string, string> values);
}

public sealed partial class NotificationTemplates : INotificationTemplates
{
    private readonly Dictionary<string, NotificationTemplate> _templates;

    public NotificationTemplates()
    {
        using var resource = typeof(NotificationTemplates).Assembly.GetManifestResourceStream(
            "Dokoon.Modules.Notifications.Infrastructure.Templates.notification-templates.json")
            ?? throw new InvalidOperationException("Notification templates resource is missing.");
        var templates = JsonSerializer.Deserialize<NotificationTemplate[]>(resource)
            ?? throw new InvalidOperationException("Notification templates resource is empty.");
        _templates = templates.ToDictionary(template => template.Kind, StringComparer.Ordinal);
        foreach (var kind in NotificationKinds.All)
        {
            if (!_templates.TryGetValue(kind, out var template)
                || string.IsNullOrWhiteSpace(template.Title) || string.IsNullOrWhiteSpace(template.Body))
            {
                throw new InvalidOperationException($"Missing title or body for notification kind '{kind}'.");
            }
        }
    }

    public NotificationTemplate Get(string kind) => _templates.TryGetValue(kind, out var template)
        ? template
        : throw new ArgumentException("Unknown notification kind.", nameof(kind));

    public string Render(string text, IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return Placeholder().Replace(text,
            match => values.TryGetValue(match.Groups[1].Value, out var value) ? value : match.Value);
    }

    [GeneratedRegex(@"\{([a-zA-Z][a-zA-Z0-9_]*)\}")]
    private static partial Regex Placeholder();
}

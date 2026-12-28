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

    public NotificationTemplates() : this(ReadTemplates()) { }

    private static NotificationTemplate[] ReadTemplates()
    {
        using var resource = typeof(NotificationTemplates).Assembly.GetManifestResourceStream(
            "Dokoon.Modules.Notifications.Infrastructure.Templates.notification-templates.json")
            ?? throw new InvalidOperationException("Notification templates resource is missing.");
        return JsonSerializer.Deserialize<NotificationTemplate[]>(resource)
            ?? throw new InvalidOperationException("Notification templates resource is empty.");
    }

    internal NotificationTemplates(IEnumerable<NotificationTemplate> templates)
    {
        _templates = templates.ToDictionary(template => template.Kind, StringComparer.Ordinal);
        foreach (var kind in _templates.Keys)
        {
            if (!NotificationKinds.All.Contains(kind, StringComparer.Ordinal))
            {
                throw new InvalidOperationException($"Unknown notification kind '{kind}'.");
            }
        }

        foreach (var kind in NotificationKinds.All)
        {
            if (!_templates.TryGetValue(kind, out var template)
                || string.IsNullOrWhiteSpace(template.Title) || string.IsNullOrWhiteSpace(template.Body))
            {
                throw new InvalidOperationException($"Missing title or body for notification kind '{kind}'.");
            }

            ValidatePlaceholders(kind, template.Title);
            ValidatePlaceholders(kind, template.Body);
        }
    }

    private static void ValidatePlaceholders(string kind, string text)
    {
        foreach (Match match in Placeholder().Matches(text))
        {
            var key = match.Groups[1].Value;
            if (key is not ("number" or "restaurant" or "amount" or "reason"))
            {
                throw new InvalidOperationException($"Unknown placeholder '{key}' for notification kind '{kind}'.");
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

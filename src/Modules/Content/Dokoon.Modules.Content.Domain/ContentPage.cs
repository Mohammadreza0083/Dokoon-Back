using Dokoon.SharedKernel;

namespace Dokoon.Modules.Content.Domain;

/// <summary>About, terms or privacy. Text is data from the admin; a page is visible once published.</summary>
public sealed class ContentPage : AggregateRoot<Guid>
{
    public const int MaxTitleLength = 200;
    public const int MaxBodyLength = 100_000;
    public const int MaxVersionLength = 32;

    private ContentPage() { }

    public ContentKey Key { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;
    public string Version { get; private set; } = string.Empty;
    public DateTimeOffset? PublishedAt { get; private set; }

    public bool IsPublished => PublishedAt is not null;

    /// <summary>An unpublished draft. Throws for an empty or too long title, body or version.</summary>
    public static ContentPage Draft(ContentKey key, string title, string body, string version)
        => new()
        {
            Id = Ids.New(),
            Key = key,
            Title = Text.Required(title, MaxTitleLength, nameof(title)),
            Body = Text.Required(body, MaxBodyLength, nameof(body)),
            Version = Text.Required(version, MaxVersionLength, nameof(version)),
        };

    public void Publish(DateTimeOffset now) => PublishedAt = now;

    public void Unpublish() => PublishedAt = null;

    public void Replace(string title, string body, string version)
    {
        Title = Text.Required(title, MaxTitleLength, nameof(title));
        Body = Text.Required(body, MaxBodyLength, nameof(body));
        Version = Text.Required(version, MaxVersionLength, nameof(version));
    }
}

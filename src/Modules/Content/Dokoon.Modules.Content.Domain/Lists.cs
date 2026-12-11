using Dokoon.SharedKernel;

namespace Dokoon.Modules.Content.Domain;

public enum DocTypeStage { Registration, Later }
/// <summary>A document a partner uploads during onboarding; the admin manages the list (B-56).</summary>
public sealed class DocType : AggregateRoot<Guid>
{
    /// <summary>Formats a document may have. Uploads re-encode images; PDFs are B-28's concern.</summary>
    public static readonly IReadOnlySet<string> AllowedMimeTypes = new HashSet<string>(StringComparer.Ordinal)
    { "image/jpeg", "image/png", "image/webp", "application/pdf" };

    public const int MaxLabelLength = 100;
    public const int MaxHintLength = 300;
    public const int MaxSizeMb = 20;

    private DocType() { }

    public PartnerAudience Audience { get; private set; }
    public string Label { get; private set; } = string.Empty;
    public string? Hint { get; private set; }
    public bool Required { get; private set; }
    public IReadOnlyList<string> Accept { get; private set; } = [];
    public int MaxMb { get; private set; }
    public int SortOrder { get; private set; }
    public bool IsActive { get; private set; }

    /// <summary>Active on creation. Throws for an empty label, an unknown mime type, no mime type or a size outside 1..20 MB.</summary>
    public static DocType Create(PartnerAudience audience, string label, string? hint, bool required, IReadOnlyList<string> accept, int maxMb, int sortOrder)
    {
        ArgumentNullException.ThrowIfNull(accept);
        if (!Enum.IsDefined(audience))
        {
            throw new ArgumentOutOfRangeException(nameof(audience), audience, "Unknown audience.");
        }

        if (accept.Count == 0 || accept.Any(m => !AllowedMimeTypes.Contains(m)))
        {
            throw new ArgumentException("Accept at least one allowed type.", nameof(accept));
        }

        if (maxMb is < 1 or > MaxSizeMb)
        {
            throw new ArgumentException($"The size limit is 1..{MaxSizeMb} MB.", nameof(maxMb));
        }

        return new DocType
        {
            Id = Ids.New(),
            Audience = audience,
            Label = Text.Required(label, MaxLabelLength, nameof(label)),
            Hint = Text.Optional(hint, MaxHintLength, nameof(hint)),
            Required = required,
            Accept = accept.Distinct(StringComparer.Ordinal).ToList(),
            MaxMb = maxMb,
            SortOrder = sortOrder,
            IsActive = true,
        };
    }

    // TDD skeleton (E5)
    public string Key => throw new NotImplementedException();
    public DocTypeStage Stage => throw new NotImplementedException();

    public static DocType Create(PartnerAudience audience, string label, string? hint, bool required, IReadOnlyList<string> accept, int maxMb, int sortOrder, string key, DocTypeStage stage = DocTypeStage.Registration)
        => throw new NotImplementedException();

    public void Deactivate() => IsActive = false;
}

/// <summary>Why a restaurant rejects an order.</summary>
public sealed class RejectReason : AggregateRoot<Guid>
{
    public const int MaxLabelLength = 100;

    private RejectReason() { }

    public string Label { get; private set; } = string.Empty;
    public int SortOrder { get; private set; }
    public bool IsActive { get; private set; }

    public static RejectReason Create(string label, int sortOrder)
        => new() { Id = Ids.New(), Label = Text.Required(label, MaxLabelLength, nameof(label)), SortOrder = sortOrder, IsActive = true };

    public void Deactivate() => IsActive = false;
}

public sealed class Faq : AggregateRoot<Guid>
{
    public const int MaxQuestionLength = 300;
    public const int MaxAnswerLength = 4000;

    private Faq() { }

    public string Question { get; private set; } = string.Empty;
    public string Answer { get; private set; } = string.Empty;
    public int SortOrder { get; private set; }
    public bool IsActive { get; private set; }

    public static Faq Create(string question, string answer, int sortOrder)
        => new()
        {
            Id = Ids.New(),
            Question = Text.Required(question, MaxQuestionLength, nameof(question)),
            Answer = Text.Required(answer, MaxAnswerLength, nameof(answer)),
            SortOrder = sortOrder,
            IsActive = true,
        };

    public void Deactivate() => IsActive = false;
}

public sealed class SupportContact : AggregateRoot<Guid>
{
    public static readonly IReadOnlySet<string> Kinds = new HashSet<string>(StringComparer.Ordinal) { "phone", "email", "hours" };
    public const int MaxTextLength = 200;

    private SupportContact() { }

    /// <summary>phone, email or hours.</summary>
    public string Kind { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string Value { get; private set; } = string.Empty;
    public int SortOrder { get; private set; }

    public static SupportContact Create(string kind, string title, string value, int sortOrder)
        => Kinds.Contains(kind)
            ? new SupportContact
            {
                Id = Ids.New(),
                Kind = kind,
                Title = Text.Required(title, MaxTextLength, nameof(title)),
                Value = Text.Required(value, MaxTextLength, nameof(value)),
                SortOrder = sortOrder,
            }
            : throw new ArgumentException("Unknown contact kind.", nameof(kind));
}

public sealed class SocialLink : AggregateRoot<Guid>
{
    public const int MaxTextLength = 200;

    private SocialLink() { }

    public string Title { get; private set; } = string.Empty;
    public string Handle { get; private set; } = string.Empty;
    public string Url { get; private set; } = string.Empty;
    public int SortOrder { get; private set; }

    /// <summary>Throws unless <paramref name="url"/> is an absolute https URL.</summary>
    public static SocialLink Create(string title, string handle, string url, int sortOrder)
    {
        // The apps render it as a link: only absolute https, never javascript: or a relative path.
        if (url is null || url.Length > MaxTextLength || !Uri.TryCreate(url, UriKind.Absolute, out var parsed) || parsed.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("A social link must be an absolute https URL.", nameof(url));
        }

        return new SocialLink
        {
            Id = Ids.New(),
            Title = Text.Required(title, MaxTextLength, nameof(title)),
            Handle = Text.Required(handle, MaxTextLength, nameof(handle)),
            Url = url,
            SortOrder = sortOrder,
        };
    }
}

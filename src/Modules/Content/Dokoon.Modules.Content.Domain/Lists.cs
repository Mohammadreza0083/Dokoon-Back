using System.Text.RegularExpressions;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Content.Domain;

/// <summary>Where the onboarding wizard asks for a document: during registration or later from the panel.</summary>
public enum DocTypeStage { Registration, Later }

/// <summary>A document a partner uploads during onboarding; the admin manages the list (B-56).</summary>
public sealed partial class DocType : AggregateRoot<Guid>
{
    /// <summary>Formats a document may have. Uploads re-encode images; PDFs are B-28's concern.</summary>
    public static readonly IReadOnlySet<string> AllowedMimeTypes = new HashSet<string>(StringComparer.Ordinal)
    { "image/jpeg", "image/png", "image/webp", "application/pdf" };

    /// <summary>What the media pipeline can actually ingest today: images only.</summary>
    public static readonly IReadOnlySet<string> ImageMimeTypes = new HashSet<string>(StringComparer.Ordinal)
    { "image/jpeg", "image/png", "image/webp" };

    public const int MaxLabelLength = 100;
    public const int MaxHintLength = 300;
    public const int MaxSizeMb = 20;
    public const int MaxImageSizeMb = 5;
    public const int MaxKeyLength = 40;
    public const int MinKeyLength = 2;

    private DocType() { }

    public PartnerAudience Audience { get; private set; }
    public string Label { get; private set; } = string.Empty;
    public string? Hint { get; private set; }
    public bool Required { get; private set; }
    public IReadOnlyList<string> Accept { get; private set; } = [];
    public int MaxMb { get; private set; }
    public int SortOrder { get; private set; }
    public bool IsActive { get; private set; }

    /// <summary>Stable ASCII identifier used by seed, logs and tests; the wire id stays the Guid Id.</summary>
    public string Key { get; private set; } = string.Empty;

    public DocTypeStage Stage { get; private set; }

    /// <summary>
    /// Legacy (Ruling 6), do not use for new code: existing admin callers still rely on PDF and up to
    /// 20 MB. Onboarding uses the keyed overload below (images only, 5 MB, stage). Active on creation.
    /// Throws for an empty label, an unknown mime type, no mime type or a size outside 1..20 MB.
    /// </summary>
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

    /// <summary>
    /// The keyed onboarding API: images only (the media pipeline cannot ingest PDF yet) up to 5 MB,
    /// an ASCII key and an explicit stage. The legacy overload above stays for existing admin callers.
    /// </summary>
    public static DocType Create(PartnerAudience audience, string label, string? hint, bool required, IReadOnlyList<string> accept, int maxMb, int sortOrder, string key, DocTypeStage stage = DocTypeStage.Registration)
    {
        ArgumentNullException.ThrowIfNull(accept);
        if (!Enum.IsDefined(audience))
        {
            throw new ArgumentOutOfRangeException(nameof(audience), audience, "Unknown audience.");
        }

        if (key is null || key.Length is < MinKeyLength or > MaxKeyLength || !KeyPattern().IsMatch(key))
        {
            throw new ArgumentException("The key is 2..40 lowercase ASCII letters, digits or dashes.", nameof(key));
        }

        if (!Enum.IsDefined(stage))
        {
            throw new ArgumentOutOfRangeException(nameof(stage), stage, "Unknown stage.");
        }

        if (accept.Count == 0 || accept.Any(m => !ImageMimeTypes.Contains(m)))
        {
            throw new ArgumentException("Accept at least one image type.", nameof(accept));
        }

        if (maxMb is < 1 or > MaxImageSizeMb)
        {
            throw new ArgumentException($"The size limit is 1..{MaxImageSizeMb} MB.", nameof(maxMb));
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
            Key = key,
            Stage = stage,
        };
    }

    [GeneratedRegex(@"^[a-z0-9-]{2,40}\z")]
    private static partial Regex KeyPattern();

    public void Deactivate() => IsActive = false;
}

/// <summary>
/// Legacy table, no longer read: the reasons live in the admin's support settings
/// (<c>IRejectReasons</c>). Kept so that dropping the table is a separate, deliberate migration.
/// </summary>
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

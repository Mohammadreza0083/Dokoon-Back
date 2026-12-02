using Dokoon.SharedKernel;

namespace Dokoon.Modules.Content.Domain;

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
        => throw new NotImplementedException();

    public void Deactivate() => throw new NotImplementedException();
}

/// <summary>Why a restaurant rejects an order.</summary>
public sealed class RejectReason : AggregateRoot<Guid>
{
    public const int MaxLabelLength = 100;

    private RejectReason() { }

    public string Label { get; private set; } = string.Empty;
    public int SortOrder { get; private set; }
    public bool IsActive { get; private set; }

    public static RejectReason Create(string label, int sortOrder) => throw new NotImplementedException();

    public void Deactivate() => throw new NotImplementedException();
}

public sealed class Faq : AggregateRoot<Guid>
{
    private Faq() { }

    public string Question { get; private set; } = string.Empty;
    public string Answer { get; private set; } = string.Empty;
    public int SortOrder { get; private set; }
    public bool IsActive { get; private set; }

    public static Faq Create(string question, string answer, int sortOrder) => throw new NotImplementedException();

    public void Deactivate() => throw new NotImplementedException();
}

public sealed class SupportContact : AggregateRoot<Guid>
{
    private SupportContact() { }

    /// <summary>phone, email or hours.</summary>
    public string Kind { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string Value { get; private set; } = string.Empty;
    public int SortOrder { get; private set; }

    public static SupportContact Create(string kind, string title, string value, int sortOrder) => throw new NotImplementedException();
}

public sealed class SocialLink : AggregateRoot<Guid>
{
    private SocialLink() { }

    public string Title { get; private set; } = string.Empty;
    public string Handle { get; private set; } = string.Empty;
    public string Url { get; private set; } = string.Empty;
    public int SortOrder { get; private set; }

    /// <summary>Throws unless <paramref name="url"/> is an absolute https URL.</summary>
    public static SocialLink Create(string title, string handle, string url, int sortOrder) => throw new NotImplementedException();
}

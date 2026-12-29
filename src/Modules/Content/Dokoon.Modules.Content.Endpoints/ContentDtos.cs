using System.Text.Json.Serialization;
using Dokoon.Modules.Content.Application.Abstractions;

namespace Dokoon.Modules.Content.Endpoints;

// Wire shapes of the contracts. Views from the Application layer are never serialized directly
// where a contract names its fields differently.

/// <summary>Customer contract: /support/info.</summary>
/// <param name="Contacts">Phone, email and hours rows.</param>
/// <param name="Faqs">Questions and answers.</param>
/// <param name="Socials">Social accounts.</param>
public sealed record SupportInfoResponse(IReadOnlyList<SupportContactResponse> Contacts, IReadOnlyList<FaqResponse> Faqs, IReadOnlyList<SocialResponse> Socials)
{
    /// <summary>Public support number.</summary>
    public string? Phone { get; init; }
    /// <summary>Service schedule.</summary>
    public Contracts.PublicWorkingHours? WorkingHours { get; init; }
    /// <summary>Grace period for an active order.</summary>
    public int? ActiveOrderGraceMinutes { get; init; }
    /// <summary>Allowed ticket attachments.</summary>
    public Contracts.PublicAttachmentRules? Attachments { get; init; }

    /// <summary>Maps the query result.</summary>
    public static SupportInfoResponse From(SupportInfoView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return new(
            view.Contacts.Select(c => new SupportContactResponse(c.Kind, c.Title, c.Value)).ToList(),
            view.Faqs.Select(f => new FaqResponse(f.Question, f.Answer)).ToList(),
            view.Socials.Select(s => new SocialResponse(s.Title, s.Handle, s.Url)).ToList())
        {
            Phone = view.Settings?.Phone,
            WorkingHours = view.Settings?.WorkingHours,
            ActiveOrderGraceMinutes = view.Settings?.ActiveOrderGraceMinutes,
            Attachments = view.Settings?.Attachments
        };
    }
}

/// <summary>One way to reach support.</summary>
/// <param name="Kind">phone, email or hours.</param>
/// <param name="Title">Label shown to the user.</param>
/// <param name="Value">The number, address or hours.</param>
public sealed record SupportContactResponse(string Kind, string Title, string Value);

/// <summary>One question and its answer (contract fields q and a).</summary>
/// <param name="Q">Question.</param>
/// <param name="A">Answer.</param>
public sealed record FaqResponse([property: JsonPropertyName("q")] string Q, [property: JsonPropertyName("a")] string A);

/// <summary>A social account.</summary>
/// <param name="Title">Network name.</param>
/// <param name="Handle">Account handle.</param>
/// <param name="Url">Absolute https link.</param>
public sealed record SocialResponse(string Title, string Handle, string Url);

/// <summary>Restaurant contract: DocType.</summary>
/// <param name="Id">Document type id.</param>
/// <param name="Label">Name of the document.</param>
/// <param name="Hint">Help text; omitted when there is none.</param>
/// <param name="Required">Whether onboarding needs it.</param>
/// <param name="Accept">Allowed mime types.</param>
/// <param name="MaxMb">Size limit in MB.</param>
public sealed record RestaurantDocTypeResponse(
    string Id,
    string Label,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Hint,
    bool Required,
    IReadOnlyList<string> Accept,
    int MaxMb)
{
    /// <summary>Maps the query result.</summary>
    public static RestaurantDocTypeResponse From(DocTypeView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return new(view.Id.ToString(), view.Label, view.Hint, view.Required, view.Accept, view.MaxMb);
    }
}

/// <summary>Courier contract: DocType (the help text is called "sub").</summary>
/// <param name="Id">Document type id.</param>
/// <param name="Label">Name of the document.</param>
/// <param name="Sub">Help text; omitted when there is none.</param>
/// <param name="Required">Whether onboarding needs it.</param>
public sealed record CourierDocTypeResponse(
    string Id,
    string Label,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Sub,
    bool Required)
{
    /// <summary>Maps the query result.</summary>
    public static CourierDocTypeResponse From(DocTypeView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return new(view.Id.ToString(), view.Label, view.Hint, view.Required);
    }
}

/// <summary>Restaurant contract: a reason to reject an order.</summary>
/// <param name="Id">Reason id.</param>
/// <param name="Label">Text shown to the restaurant.</param>
/// <param name="Fault">Who is at fault: RESTAURANT, LOGHMECHI, CUSTOMER or NONE.</param>
/// <param name="AppliesTo">Fulfillment types the reason can be used for: DELIVERY and/or PICKUP.</param>
public sealed record RejectReasonResponse(string Id, string Label, string Fault, IReadOnlyList<string> AppliesTo);

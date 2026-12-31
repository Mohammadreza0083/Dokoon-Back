using Dokoon.SharedKernel;

namespace Dokoon.Modules.Content.Domain;

public static class ContentErrors
{
    public static readonly Error UnknownKey = new("CONTENT_KEY_INVALID", "Unknown content page.", ErrorKind.Validation);
}

/// <summary>Who a data-driven list is for.</summary>
public enum PartnerAudience { Restaurant, Courier }

/// <summary>The public pages the customer contract names: /content/{about|terms|privacy|cookies|partner-terms}.</summary>
public enum ContentKey { About, Terms, Privacy, PartnerTerms, Cookies }

public static class ContentKeys
{
    /// <summary>Exact lower-case match, as on the wire.</summary>
    public static bool TryParse(string? value, out ContentKey key)
    {
        switch (value)
        {
            case "about":
                key = ContentKey.About;
                return true;
            case "terms":
                key = ContentKey.Terms;
                return true;
            case "privacy":
                key = ContentKey.Privacy;
                return true;
            case "cookies":
                key = ContentKey.Cookies;
                return true;
            case "partner-terms":
                key = ContentKey.PartnerTerms;
                return true;
            default:
                key = default;
                return false;
        }
    }
}

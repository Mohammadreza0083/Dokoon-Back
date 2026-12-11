namespace Dokoon.Modules.Identity.Application.Abstractions;

/// <summary>Onboarding status values exactly as the restaurant and courier contracts spell them.</summary>
public static class PartnerStatuses
{
    public const string New = "new";
    public const string Pending = "pending";
    public const string NeedsDocs = "needs_docs";
    public const string Rejected = "rejected";
    public const string Active = "active";
    public const string Approved = "approved";
    public const string Suspended = "suspended";
}

/// <summary>
/// The onboarding status a restaurant manager or courier sees right after signing in. Onboarding
/// (E5, B-28/B-29) owns it; until then a stand-in answers "pending" for everyone.
/// </summary>
public interface IPartnerStatusReader
{
    Task<string> RestaurantStatusAsync(Guid userId, CancellationToken ct);
    Task<string> CourierStatusAsync(Guid userId, CancellationToken ct);
}

using Dokoon.SharedKernel;

namespace Dokoon.Modules.Customers.Domain;

/// <summary>Stable codes; the apps show their own text by code.</summary>
public static class CustomerErrors
{
    public static readonly Error InvalidOrderBlockExpiration = new("VALIDATION", "The block expiration must be in the future.", ErrorKind.Validation);
    public static readonly Error NameInvalid = new("NAME_INVALID", "The name must be 1 to 60 characters.", ErrorKind.Validation);

    /// <summary>A referral code can be set once, and only before the first order.</summary>
    public static readonly Error ReferralLocked = new("REFERRAL_LOCKED", "A referral code can no longer be set.", ErrorKind.Conflict);

    /// <summary>Unknown code, or the customer's own code.</summary>
    public static readonly Error ReferralInvalid = new("REFERRAL_INVALID", "This referral code is not valid.", ErrorKind.Validation);

    public static readonly Error CityUnknown = new("CITY_UNKNOWN", "This city is not served.", ErrorKind.Validation);

    public static readonly Error AccountDeleted = new("ACCOUNT_DELETED", "This account was deleted.", ErrorKind.Unauthorized);

    /// <summary>Same code as Geo's; the apps show one text for it.</summary>
    public static readonly Error OutOfZone = new("OUT_OF_ZONE", "This location is outside the service area.", ErrorKind.Validation);

    public static readonly Error AddressLimitReached = new("ADDRESS_LIMIT_REACHED", "You can keep at most 20 addresses.", ErrorKind.Validation);

    /// <summary>B-21: at most 200 saved restaurants.</summary>
    public static readonly Error FavoriteLimitReached = new("FAVORITE_LIMIT_REACHED", "You can save at most 200 restaurants.", ErrorKind.Validation);
}

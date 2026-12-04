using Dokoon.SharedKernel;

namespace Dokoon.Modules.Customers.Domain;

/// <summary>Stable codes; the apps show their own text by code.</summary>
public static class CustomerErrors
{
    public static readonly Error NameInvalid = new("NAME_INVALID", "The name must be 1 to 60 characters.", ErrorKind.Validation);

    /// <summary>A referral code can be set once, and only before the first order.</summary>
    public static readonly Error ReferralLocked = new("REFERRAL_LOCKED", "A referral code can no longer be set.", ErrorKind.Conflict);

    /// <summary>Unknown code, or the customer's own code.</summary>
    public static readonly Error ReferralInvalid = new("REFERRAL_INVALID", "This referral code is not valid.", ErrorKind.Validation);

    public static readonly Error CityUnknown = new("CITY_UNKNOWN", "This city is not served.", ErrorKind.Validation);

    public static readonly Error AccountDeleted = new("ACCOUNT_DELETED", "This account was deleted.", ErrorKind.Unauthorized);
}

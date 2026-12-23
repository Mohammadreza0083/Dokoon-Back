using Dokoon.SharedKernel;

namespace Dokoon.Modules.Catalog.Domain;

/// <summary>Stable codes of the catalog; the apps show their own text by code.</summary>
public static class CatalogErrors
{
    public static readonly Error NameInvalid = new("NAME_INVALID", "The name has an invalid length.", ErrorKind.Validation);
    public static readonly Error AddressInvalid = new("ADDRESS_INVALID", "The address is too short.", ErrorKind.Validation);
    public static readonly Error HoursInvalid = new("HOURS_INVALID", "The weekly hours are not valid.", ErrorKind.Validation);
    public static readonly Error CourierAvailabilityInvalid = new("INVALID_TRANSITION", "The restaurant does not operate its own courier.", ErrorKind.Conflict);
    public static readonly Error OwnCourierSettingsInvalid = new("OWN_COURIER_SETTINGS_INVALID", "An own courier needs a non-negative fee and a positive radius.", ErrorKind.Validation);
    public static readonly Error EtaInvalid = new("ETA_INVALID", "etaMin and etaMax must be 5..120 and etaMin <= etaMax.", ErrorKind.Validation);
    public static readonly Error CategoryNotEmpty = new("CATEGORY_NOT_EMPTY", "The category still has foods.", ErrorKind.Conflict);
    public static readonly Error CategoryUnknown = new("CATEGORY_UNKNOWN", "The category does not belong to this restaurant.", ErrorKind.Validation);
    public static readonly Error MenuLimitReached = new("MENU_LIMIT_REACHED", "The menu has reached its size limit.", ErrorKind.Validation);
    public static readonly Error PriceInvalid = new("PRICE_INVALID", "The price is out of range.", ErrorKind.Validation);
    public static readonly Error OptionGroupInvalid = new("OPTION_GROUP_INVALID", "An option group is not valid.", ErrorKind.Validation);

    /// <summary>Status 409 by the restaurant contract.</summary>
    public static readonly Error DiscountInvalid = new("DISCOUNT_INVALID", "The discount breaks the discount rules.", ErrorKind.Conflict);

    public static readonly Error UploadUnknown = new("UPLOAD_UNKNOWN", "The upload does not exist or is not yours.", ErrorKind.Validation);
    public static readonly Error PhotoNotPending = new("PHOTO_NOT_PENDING", "There is no photo waiting for review.", ErrorKind.Conflict);
    public static readonly Error OutOfZone = new("OUT_OF_ZONE", "This location is outside the service area.", ErrorKind.Validation);
    public static readonly Error QueryInvalid = new("QUERY_INVALID", "The search text must be 2 to 60 characters.", ErrorKind.Validation);
}

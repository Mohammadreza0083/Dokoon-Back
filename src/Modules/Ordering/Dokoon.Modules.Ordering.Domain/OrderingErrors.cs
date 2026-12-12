using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Domain;

/// <summary>Business failures of the ordering module; codes are the contract's error codes.</summary>
public static class OrderingErrors
{
    public static readonly Error RestaurantClosed = new("RESTAURANT_CLOSED", "The restaurant is closed right now.", ErrorKind.Conflict);
    public static readonly Error ItemUnavailable = new("ITEM_UNAVAILABLE", "An item is no longer available.", ErrorKind.Conflict);
    public static readonly Error AddressInvalid = new("ADDRESS_INVALID", "The address is invalid.", ErrorKind.Validation);
    public static readonly Error OutOfZone = new("OUT_OF_ZONE", "The address is outside the restaurant's delivery zone.", ErrorKind.Validation);

    public static Error OptionInvalid(Guid? groupId = null)
        => new("OPTION_INVALID", "An option selection is invalid.", ErrorKind.Validation)
        {
            Details = groupId is { } id ? new Dictionary<string, object?> { ["groupId"] = id } : null,
        };
}

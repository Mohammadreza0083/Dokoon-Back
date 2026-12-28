using Dokoon.SharedKernel;

namespace Dokoon.Modules.Onboarding.Domain;

/// <summary>Stable codes shared with the partner contracts; the frontend renders the Persian text.</summary>
public static class OnboardingErrors
{
    public static readonly Error AlreadyRegistered = new("ALREADY_REGISTERED", "This account is already registered.", ErrorKind.Conflict);
    public static readonly Error NotRegistered = new("NOT_REGISTERED", "Register before doing this.", ErrorKind.Conflict);
    public static readonly Error OutOfZone = new("OUT_OF_ZONE", "This location is outside the service area.", ErrorKind.Validation);
    public static readonly Error ShebaInvalid = new("SHEBA_INVALID", "The Sheba number is invalid.", ErrorKind.Validation);
    public static readonly Error ShebaUnchanged = new("SHEBA_UNCHANGED", "The new Sheba is the same as the current one.", ErrorKind.Validation);
    public static readonly Error ShebaChangePending = new("SHEBA_CHANGE_PENDING", "A Sheba change is already waiting for review.", ErrorKind.Conflict);
    public static readonly Error ShebaRequestNotPending = new("SHEBA_REQUEST_NOT_PENDING", "This Sheba change is no longer waiting for review.", ErrorKind.Conflict);
    public static readonly Error ShebaApplicantNotEligible = new("SHEBA_APPLICANT_NOT_ELIGIBLE", "The applicant can no longer have a Sheba of its own.", ErrorKind.Conflict);
    public static readonly Error NationalIdInvalid = new("NATIONAL_ID_INVALID", "The national id is invalid.", ErrorKind.Validation);
    public static readonly Error DocTypeUnknown = new("DOC_TYPE_UNKNOWN", "This document type is not available.", ErrorKind.Validation);
    public static readonly Error UploadNotFound = new("UPLOAD_NOT_FOUND", "The uploaded file was not found.", ErrorKind.Validation);
    public static readonly Error FleetDriverNoDocuments = new("FLEET_DRIVER_NO_DOCUMENTS", "Fleet drivers upload no documents.", ErrorKind.Forbidden);
    public static readonly Error FleetDriverNoSheba = new("FLEET_DRIVER_NO_SHEBA", "Fleet drivers have no Sheba; the fleet is paid.", ErrorKind.Forbidden);
    public static readonly Error CourierNotActive = new("COURIER_NOT_ACTIVE", "Only an approved courier can be suspended.", ErrorKind.Conflict);
    public static readonly Error NotFleetManager = new("NOT_FLEET_MANAGER", "This account does not manage a fleet.", ErrorKind.Forbidden);
    public static readonly Error FleetSuspended = new("FLEET_SUSPENDED", "The fleet is suspended.", ErrorKind.Conflict);
    public static readonly Error FleetDriverLimit = new("FLEET_DRIVER_LIMIT", "The fleet has reached its driver limit.", ErrorKind.Conflict);
    public static readonly Error DriverExists = new("DRIVER_EXISTS", "This driver is already in the fleet.", ErrorKind.Conflict);
    public static readonly Error DriverInOtherFleet = new("DRIVER_IN_OTHER_FLEET", "This driver belongs to another fleet.", ErrorKind.Conflict);
    public static readonly Error PhoneIsIndependentCourier = new("PHONE_IS_INDEPENDENT_COURIER", "This number is an independent courier.", ErrorKind.Conflict);
    public static readonly Error PhoneUnavailable = new("PHONE_UNAVAILABLE", "This number cannot be used.", ErrorKind.Conflict);

    /// <summary>Adds the contract's field details ("details.fields.&lt;field&gt;") to a validation error.</summary>
    public static Error AtField(this Error error, string field) => error with
    {
        Details = new Dictionary<string, object?>
        {
            ["fields"] = new Dictionary<string, string[]> { [field] = [error.Message] },
        },
    };
}

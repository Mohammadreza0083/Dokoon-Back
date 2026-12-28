using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Onboarding.Domain;

public enum RestaurantApplicationStatus { Pending, Rejected, Active }

/// <summary>What a restaurant submits: the contract fields, with the Sheba already parsed.</summary>
public sealed record RestaurantRegistration(string Name, string AddressText, double Lat, double Lng, Guid CityId, Sheba Sheba, bool AllowCash,
    string? DeliveryProvider = null, long? OwnCourierFee = null, double? OwnCourierRadiusKm = null);

/// <summary>
/// One restaurant's registration (B-28), keyed by its manager. A rejected application is reused:
/// submitting again brings the same row back to Pending. Approval is E11's job; here it only exists
/// for tests and the future admin endpoint.
/// </summary>
public sealed class RestaurantApplication : AggregateRoot<Guid>
{
    public const int NameMinLength = 2;
    public const int NameMaxLength = 80;
    public const int AddressMinLength = 8;
    public const int AddressMaxLength = 300;
    public const int RejectReasonMaxLength = 300;

    private RestaurantApplication() { }

    public Guid ManagerUserId { get; private set; }
    public RestaurantApplicationStatus Status { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string AddressText { get; private set; } = string.Empty;
    public double Lat { get; private set; }
    public double Lng { get; private set; }
    public Guid CityId { get; private set; }

    /// <summary>The full account number: financial settlement (E10) needs it. Never logged, masked on the wire.</summary>
    public string Sheba { get; private set; } = string.Empty;

    public bool AllowCash { get; private set; }
    public string? DeliveryProvider { get; private set; }
    public long? OwnCourierFee { get; private set; }
    public double? OwnCourierRadiusKm { get; private set; }
    public string? RejectReason { get; private set; }
    public DateTimeOffset SubmittedAt { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }

    /// <summary>Postgres xmin row version; a lost race becomes a 409, not a silent overwrite.</summary>
    public uint Version { get; private set; }

    public static Result<RestaurantApplication> Submit(Guid managerUserId, RestaurantRegistration registration, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(registration);
        if (managerUserId == Guid.Empty)
        {
            return CommonErrors.Validation(new Dictionary<string, string[]> { ["user"] = ["A user is required."] });
        }

        var valid = Validate(registration);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        var application = new RestaurantApplication { Id = Ids.New(), ManagerUserId = managerUserId };
        application.Apply(registration, now);
        application.RaiseSubmitted(now);
        return application;
    }

    /// <summary>A rejected application goes back to Pending with the new data; pending or active is refused.</summary>
    public Result Resubmit(RestaurantRegistration registration, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(registration);
        if (Status != RestaurantApplicationStatus.Rejected)
        {
            return OnboardingErrors.AlreadyRegistered;
        }

        var valid = Validate(registration);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        Apply(registration, now);
        RejectReason = null;
        DecidedAt = null;
        RaiseSubmitted(now);
        return Result.Success();
    }

    public Result Approve(DateTimeOffset now)
    {
        switch (Status)
        {
            case RestaurantApplicationStatus.Active:
                return Result.Success();
            case RestaurantApplicationStatus.Rejected:
                return OnboardingErrors.AlreadyRegistered;
        }

        Status = RestaurantApplicationStatus.Active;
        DecidedAt = now;
        Raise(new RestaurantApplicationApproved(Ids.New(), now, ManagerUserId));
        return Result.Success();
    }

    public Result Reject(string reason, DateTimeOffset now)
    {
        if (Status != RestaurantApplicationStatus.Pending)
        {
            return OnboardingErrors.AlreadyRegistered;
        }

        if (reason?.Trim() is not { Length: > 0 and <= RejectReasonMaxLength } clean)
        {
            return CommonErrors.Validation(new Dictionary<string, string[]> { ["reason"] = [$"The reason is 1..{RejectReasonMaxLength} characters."] });
        }

        Status = RestaurantApplicationStatus.Rejected;
        RejectReason = clean;
        DecidedAt = now;
        Raise(new RestaurantApplicationRejected(Ids.New(), now, ManagerUserId));
        return Result.Success();
    }

    private void Apply(RestaurantRegistration registration, DateTimeOffset now)
    {
        Name = registration.Name.Trim();
        AddressText = registration.AddressText.Trim();
        Lat = registration.Lat;
        Lng = registration.Lng;
        CityId = registration.CityId;
        Sheba = registration.Sheba.Value;
        AllowCash = registration.AllowCash;
        DeliveryProvider = registration.DeliveryProvider;
        OwnCourierFee = DeliveryProvider == "RESTAURANT" ? registration.OwnCourierFee : null;
        OwnCourierRadiusKm = DeliveryProvider == "RESTAURANT" ? registration.OwnCourierRadiusKm : null;
        Status = RestaurantApplicationStatus.Pending;
        SubmittedAt = now;
    }

    private void RaiseSubmitted(DateTimeOffset now)
        => Raise(new RestaurantApplicationSubmitted(Ids.New(), now, ManagerUserId, Name, AddressText, Lat, Lng, CityId, AllowCash,
            DeliveryProvider, OwnCourierFee, OwnCourierRadiusKm));

    /// <summary>An approved Sheba change: the new account replaces the old one.</summary>
    public Result ChangeSheba(string sheba)
    {
        var parsed = Dokoon.SharedKernel.Sheba.Create(sheba);
        if (parsed.IsFailure)
        {
            return parsed.Error;
        }

        Sheba = parsed.Value.Value;
        return Result.Success();
    }

    private static Result Validate(RestaurantRegistration registration)
    {
        var fields = new Dictionary<string, string[]>();
        if (registration.Name?.Trim() is not { Length: >= NameMinLength and <= NameMaxLength })
        {
            fields["name"] = [$"The name is {NameMinLength}..{NameMaxLength} characters."];
        }

        if (registration.AddressText?.Trim() is not { Length: >= AddressMinLength and <= AddressMaxLength })
        {
            fields["address"] = [$"The address is {AddressMinLength}..{AddressMaxLength} characters."];
        }

        if (GeoPoint.Create(registration.Lat, registration.Lng).IsFailure)
        {
            fields["location"] = ["A valid latitude and longitude are required."];
        }

        if (registration.CityId == Guid.Empty)
        {
            fields["city"] = ["A city is required."];
        }

        if (registration.DeliveryProvider is not (null or "LOGHMECHI" or "RESTAURANT"))
        {
            fields["deliveryProvider"] = ["Choose LOGHMECHI or RESTAURANT."];
        }

        if (registration.DeliveryProvider == "RESTAURANT")
        {
            if (registration.OwnCourierFee is not >= 0)
            {
                fields["ownCourierFee"] = ["A non-negative fee is required."];
            }

            if (registration.OwnCourierRadiusKm is not > 0 || !double.IsFinite(registration.OwnCourierRadiusKm.Value))
            {
                fields["ownCourierRadiusKm"] = ["A positive finite radius is required."];
            }
        }

        return fields.Count == 0 ? Result.Success() : CommonErrors.Validation(fields);
    }
}

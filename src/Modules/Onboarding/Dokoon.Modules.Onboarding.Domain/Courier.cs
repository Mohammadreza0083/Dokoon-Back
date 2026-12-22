using Dokoon.SharedKernel;

namespace Dokoon.Modules.Onboarding.Domain;

public enum CourierStatus { Pending, Approved, Rejected, Suspended }
public enum VehicleType { Motorcycle, Car }

/// <summary>What an independent courier sends to register; the value objects are already valid.</summary>
public sealed record IndependentCourierRegistration(string Name, NationalId NationalId, string Plate, VehicleType VehicleType, Sheba Sheba);

/// <summary>
/// A courier (B-29/B-30). Independent couriers register and upload documents; fleet drivers are added
/// by their fleet manager and carry no private data (the fleet is responsible for them).
/// </summary>
public sealed class Courier : AggregateRoot<Guid>
{
    public const int NameMinLength = 2;
    public const int NameMaxLength = 60;
    public const int PlateMinLength = 4;
    public const int PlateMaxLength = 20;
    public const int RejectReasonMaxLength = 300;

    private Courier() { }

    public Guid UserId { get; private set; }

    /// <summary>Null for an independent courier; set for a driver of one fleet.</summary>
    public Guid? FleetId { get; private set; }

    public Guid? CityId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    /// <summary>The full id for identity checks; fleet drivers have none. Never logged, masked on the wire.</summary>
    public string? NationalId { get; private set; }

    public string? Plate { get; private set; }
    public VehicleType VehicleType { get; private set; }

    /// <summary>The full account number; fleet drivers have none (the fleet is paid). Never logged.</summary>
    public string? Sheba { get; private set; }

    public CourierStatus Status { get; private set; }
    public string? RejectReason { get; private set; }

    /// <summary>Only meaningful for a fleet driver: an inactive one cannot take orders.</summary>
    public bool IsActiveInFleet { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Postgres xmin row version; a lost race becomes a 409, not a silent overwrite.</summary>
    public uint Version { get; private set; }

    public bool IsIndependent => FleetId is null;

    public static Result<Courier> RegisterIndependent(Guid userId, IndependentCourierRegistration registration, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(registration);
        var valid = Validate(userId, registration.Name, registration.Plate);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        return new Courier
        {
            Id = Ids.New(),
            UserId = userId,
            Name = registration.Name.Trim(),
            NationalId = registration.NationalId.Value,
            Plate = NormalizePlate(registration.Plate),
            VehicleType = registration.VehicleType,
            Sheba = registration.Sheba.Value,
            Status = CourierStatus.Pending,
            CreatedAt = now,
        };
    }

    /// <summary>A rejected courier sends a fresh registration: the row and its id stay.</summary>
    public Result Reregister(IndependentCourierRegistration registration, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(registration);
        if (Status != CourierStatus.Rejected)
        {
            return OnboardingErrors.AlreadyRegistered;
        }

        var valid = Validate(UserId, registration.Name, registration.Plate);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        Name = registration.Name.Trim();
        NationalId = registration.NationalId.Value;
        Plate = NormalizePlate(registration.Plate);
        VehicleType = registration.VehicleType;
        Sheba = registration.Sheba.Value;
        Status = CourierStatus.Pending;
        RejectReason = null;
        CreatedAt = now;
        return Result.Success();
    }

    public Result Reject(string reason, DateTimeOffset now)
    {
        if (Status is CourierStatus.Rejected)
        {
            return Result.Success();
        }

        if (reason?.Trim() is not { Length: > 0 and <= RejectReasonMaxLength } clean)
        {
            return CommonErrors.Validation(new Dictionary<string, string[]> { ["reason"] = [$"The reason is 1..{RejectReasonMaxLength} characters."] });
        }

        Status = CourierStatus.Rejected;
        RejectReason = clean;
        return Result.Success();
    }

    public Result Approve(DateTimeOffset now)
    {
        if (Status is CourierStatus.Approved)
        {
            return Result.Success();
        }

        Status = CourierStatus.Approved;
        RejectReason = null;
        if (FleetId is not null)
        {
            IsActiveInFleet = true;
        }

        return Result.Success();
    }

    /// <summary>A new fleet driver: approved at once and active, with no private data of his own.</summary>
    public static Result<Courier> AddToFleet(Guid userId, Guid fleetId, string name, VehicleType vehicleType, DateTimeOffset now)
    {
        if (userId == Guid.Empty || fleetId == Guid.Empty)
        {
            return CommonErrors.Validation(new Dictionary<string, string[]> { ["user"] = ["A user is required."] });
        }

        if (name?.Trim() is not { Length: >= NameMinLength and <= NameMaxLength } clean)
        {
            return CommonErrors.Validation(new Dictionary<string, string[]> { ["name"] = [$"The name is {NameMinLength}..{NameMaxLength} characters."] });
        }

        return new Courier
        {
            Id = Ids.New(),
            UserId = userId,
            FleetId = fleetId,
            Name = clean,
            VehicleType = vehicleType,
            Status = CourierStatus.Approved,
            IsActiveInFleet = true,
            CreatedAt = now,
        };
    }

    /// <summary>A rejected independent courier becomes a fleet driver: same row, private data dropped.</summary>
    public void JoinFleet(Guid fleetId, string name, VehicleType vehicleType)
    {
        FleetId = fleetId;
        CityId = null;
        Name = name.Trim();
        VehicleType = vehicleType;
        NationalId = null;
        Plate = null;
        Sheba = null;
        RejectReason = null;
        Status = CourierStatus.Approved;
        IsActiveInFleet = true;
    }

    /// <summary>
    /// Deactivating a fleet driver revokes only his courier sessions: Identity consumes the event and
    /// ends the courier-audience ones (the customer session of the same person stays). The revocation
    /// is asynchronous through the outbox; CanWorkAsync is the real gate and stops new work at once,
    /// while the session itself ends when the event is delivered.
    /// </summary>
    public void DeactivateInFleet(DateTimeOffset now)
    {
        if (FleetId is null)
        {
            return;
        }

        IsActiveInFleet = false;
        Raise(new Contracts.CourierAccessRevoked(Ids.New(), now, UserId));
    }

    public void ReactivateInFleet() => IsActiveInFleet = true;

    /// <summary>Validates the name and returns its error (oracle) instead of throwing.</summary>
    public Result Rename(string name)
    {
        if (name?.Trim() is not { Length: >= NameMinLength and <= NameMaxLength } clean)
        {
            return CommonErrors.Validation(
                new Dictionary<string, string[]> { ["name"] = [$"The name is {NameMinLength}..{NameMaxLength} characters."] });
        }

        Name = clean;
        return Result.Success();
    }

    /// <summary>An approved Sheba change (independent couriers only).</summary>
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

    public void AssignCity(Guid cityId)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(cityId, Guid.Empty);
        CityId = cityId;
    }

    public Result Suspend(DateTimeOffset now)
    {
        if (Status == CourierStatus.Suspended)
        {
            return Result.Success();
        }

        if (Status != CourierStatus.Approved)
        {
            return OnboardingErrors.CourierNotActive;
        }

        Status = CourierStatus.Suspended;
        Raise(new Contracts.CourierAccessRevoked(Ids.New(), now, UserId));
        return Result.Success();
    }

    public void Reinstate() => Status = Status == CourierStatus.Suspended ? CourierStatus.Approved : Status;

    /// <summary>Digits are folded to ASCII, spaces dropped and letters upper-cased: " AB-\u06F1\u06F2 " becomes "AB-12".</summary>
    public static string NormalizePlate(string plate)
    {
        ArgumentNullException.ThrowIfNull(plate);
        var chars = plate.Trim().Where(c => c != ' ').Select(c => c switch
        {
            >= '\u06F0' and <= '\u06F9' => (char)('0' + (c - '\u06F0')),
            >= '\u0660' and <= '\u0669' => (char)('0' + (c - '\u0660')),
            _ => char.ToUpperInvariant(c),
        });
        return string.Concat(chars);
    }

    private static Result Validate(Guid userId, string? name, string? plate)
    {
        var fields = new Dictionary<string, string[]>();
        if (userId == Guid.Empty)
        {
            fields["user"] = ["A user is required."];
        }

        if (name?.Trim() is not { Length: >= NameMinLength and <= NameMaxLength })
        {
            fields["name"] = [$"The name is {NameMinLength}..{NameMaxLength} characters."];
        }

        var normalized = plate is null ? string.Empty : NormalizePlate(plate);
        if (normalized.Length is < PlateMinLength or > PlateMaxLength)
        {
            fields["plate"] = [$"The plate is {PlateMinLength}..{PlateMaxLength} characters."];
        }

        return fields.Count == 0 ? Result.Success() : CommonErrors.Validation(fields);
    }
}

using Dokoon.SharedKernel;

namespace Dokoon.Modules.Onboarding.Domain;

public enum FleetType { Taxi, MotorTeam }
public enum FleetStatus { Active, Suspended }

/// <summary>
/// A taxi company or motor team (B-30). Only seed creates it in this phase; the admin (E11) suspends it.
/// Its manager signs in at /f and adds the drivers: the fleet, not the platform, is responsible for them.
/// </summary>
public sealed class Fleet : AggregateRoot<Guid>
{
    public const int NameMinLength = 2;
    public const int NameMaxLength = 80;

    /// <summary>Owner decision: a fleet may have this many drivers (a fleet is a company, not a person).</summary>

    private Fleet() { }

    public string Name { get; private set; } = string.Empty;
    public FleetType Type { get; private set; }
    public Guid ManagerUserId { get; private set; }
    public Guid? CityId { get; private set; }
    public FleetStatus Status { get; private set; }

    /// <summary>Settlement is between the fleet and the platform; drivers have no account of their own.</summary>
    public string? Sheba { get; private set; }
    public decimal? CommissionRate { get; private set; }
    public string? CommissionReason { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Postgres xmin row version; a lost race becomes a 409, not a silent overwrite.</summary>
    public uint Version { get; private set; }

    public static Result<Fleet> Create(string name, FleetType type, Guid managerId, DateTimeOffset now)
    {
        var fields = new Dictionary<string, string[]>();
        if (name?.Trim() is not { Length: >= NameMinLength and <= NameMaxLength })
        {
            fields["name"] = [$"The name is {NameMinLength}..{NameMaxLength} characters."];
        }

        if (!Enum.IsDefined(type))
        {
            fields["type"] = ["The fleet type is unknown."];
        }

        if (managerId == Guid.Empty)
        {
            fields["manager"] = ["A manager is required."];
        }

        return fields.Count > 0
            ? CommonErrors.Validation(fields)
            : new Fleet
            {
                Id = Ids.New(),
                Name = name!.Trim(),
                Type = type,
                ManagerUserId = managerId,
                Status = FleetStatus.Active,
                CreatedAt = now,
            };
    }

    /// <summary>
    /// Adds a driver: a brand-new courier, or an existing person (once). An independent courier in any
    /// state but Rejected is refused; a rejected one becomes a fleet driver in the same row. The error
    /// for a driver of another fleet never names that fleet.
    /// </summary>
    public Result<Courier> AddDriver(
        Guid userId, string name, VehicleType vehicleType, Courier? existing, DateTimeOffset now)
    {
        if (Status != FleetStatus.Active)
        {
            return OnboardingErrors.FleetSuspended;
        }

        if (existing is not null)
        {
            if (existing.FleetId == Id)
            {
                return OnboardingErrors.DriverExists;
            }

            if (existing.FleetId is not null)
            {
                return OnboardingErrors.DriverInOtherFleet;
            }

            if (existing.Status != CourierStatus.Rejected)
            {
                return OnboardingErrors.PhoneIsIndependentCourier;
            }
        }

        if (existing is not null)
        {
            existing.JoinFleet(Id, name, vehicleType);
            return existing;
        }

        return Courier.AddToFleet(userId, Id, name, vehicleType, now);
    }

    public void AssignCity(Guid cityId)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(cityId, Guid.Empty);
        CityId = cityId;
    }

    public Result ChangeCommission(decimal? rate, string reason)
    {
        if (rate is { } value && !FinanceCommission.ValidRate(value)) return CommonErrors.BadRequest;
        CommissionRate = rate;
        CommissionReason = reason;
        return Result.Success();
    }

    /// <summary>The account an admin checked with the bank; a fleet cannot change it on its own.</summary>
    public void SetSheba(Sheba sheba)
    {
        ArgumentNullException.ThrowIfNull(sheba);
        Sheba = sheba.Value;
    }

    public void Suspend() => Status = FleetStatus.Suspended;

    public void Activate() => Status = FleetStatus.Active;
}

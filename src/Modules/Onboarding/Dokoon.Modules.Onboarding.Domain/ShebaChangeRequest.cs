using Dokoon.SharedKernel;

namespace Dokoon.Modules.Onboarding.Domain;

public enum ShebaChangeStatus { Pending, Approved, Rejected }

/// <summary>
/// A partner's request to move payouts to another account (B-31). One pending request per user and
/// kind; an admin (E11) approves it, which writes the new account onto the partner.
/// </summary>
public sealed class ShebaChangeRequest : AggregateRoot<Guid>
{
    private ShebaChangeRequest() { }

    public Guid UserId { get; private set; }
    public DocumentOwner Kind { get; private set; }

    /// <summary>The full new account number. Never logged, never returned.</summary>
    public string NewSheba { get; private set; } = string.Empty;

    public ShebaChangeStatus Status { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }

    /// <summary>
    /// Validates the new account before anything is consumed: the same account after normalization is
    /// refused, and so is a second request while one is pending.
    /// </summary>
    public static Result<ShebaChangeRequest> Request(
        Guid userId, DocumentOwner kind, string currentSheba, string newSheba, bool hasPending, DateTimeOffset now)
    {
        if (hasPending)
        {
            return OnboardingErrors.ShebaChangePending;
        }

        var next = Sheba.Create(newSheba);
        if (next.IsFailure)
        {
            return next.Error;
        }

        var current = Sheba.Create(currentSheba);
        if (current.IsSuccess && current.Value.Value == next.Value.Value)
        {
            return OnboardingErrors.ShebaUnchanged;
        }

        return new ShebaChangeRequest
        {
            Id = Ids.New(),
            UserId = userId,
            Kind = kind,
            NewSheba = next.Value.Value,
            Status = ShebaChangeStatus.Pending,
            RequestedAt = now,
        };
    }

    public Result Approve(RestaurantApplication restaurant, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(restaurant);
        var changed = restaurant.ChangeSheba(NewSheba);
        return changed.IsFailure ? changed.Error : Decide(ShebaChangeStatus.Approved, now);
    }

    public Result Approve(Courier courier, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(courier);
        var changed = courier.ChangeSheba(NewSheba);
        return changed.IsFailure ? changed.Error : Decide(ShebaChangeStatus.Approved, now);
    }

    public Result Reject(DateTimeOffset now) => Decide(ShebaChangeStatus.Rejected, now);

    private Result Decide(ShebaChangeStatus status, DateTimeOffset now)
    {
        if (Status != ShebaChangeStatus.Pending)
        {
            return OnboardingErrors.ShebaChangePending;
        }

        Status = status;
        DecidedAt = now;
        return Result.Success();
    }
}

using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Onboarding.Domain;

public enum ShebaChangeStatus { Pending, Approved, Rejected }

/// <summary>
/// A partner's request to move payouts to another account (B-31). One pending request per user and
/// kind; an admin (E11) approves it, which writes the new account onto the partner.
/// </summary>
public sealed class ShebaChangeRequest : AggregateRoot<Guid>
{
    public const int ReasonMaxLength = 500;

    private ShebaChangeRequest() { }

    public Guid UserId { get; private set; }
    public DocumentOwner Kind { get; private set; }

    /// <summary>The full new account number. Never logged, never returned.</summary>
    public string NewSheba { get; private set; } = string.Empty;

    public ShebaChangeStatus Status { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }

    /// <summary>The account that was active when the request was decided. Never logged, only shown masked.</summary>
    public string? PreviousSheba { get; private set; }

    public Guid? DecidedBy { get; private set; }
    public string? DecisionReason { get; private set; }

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

    public Result Approve(RestaurantApplication restaurant, Guid decidedBy, string reason, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(restaurant);
        if (restaurant.ManagerUserId != UserId || Kind != DocumentOwner.Restaurant
            || restaurant.Status != RestaurantApplicationStatus.Active)
        {
            return OnboardingErrors.ShebaApplicantNotEligible;
        }

        var previous = restaurant.Sheba;
        return Approve(() => restaurant.ChangeSheba(NewSheba), previous, decidedBy, reason, now);
    }

    /// <summary>A suspended courier may still be paid what he earned; a fleet driver never has his own account.</summary>
    public Result Approve(Courier courier, Guid decidedBy, string reason, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(courier);
        if (courier.UserId != UserId || Kind != DocumentOwner.Courier || courier.FleetId is not null
            || courier.Status is not (CourierStatus.Approved or CourierStatus.Suspended))
        {
            return OnboardingErrors.ShebaApplicantNotEligible;
        }

        var previous = courier.Sheba;
        return Approve(() => courier.ChangeSheba(NewSheba), previous, decidedBy, reason, now);
    }

    public Result Reject(string? currentSheba, Guid decidedBy, string reason, DateTimeOffset now)
        => Status == ShebaChangeStatus.Pending
            ? Decide(ShebaChangeStatus.Rejected, currentSheba, decidedBy, reason, now)
            : OnboardingErrors.ShebaRequestNotPending;

    // The status is checked before the partner is touched, so a late approval never moves an account.
    private Result Approve(Func<Result> change, string? previous, Guid decidedBy, string reason, DateTimeOffset now)
    {
        if (Status != ShebaChangeStatus.Pending)
        {
            return OnboardingErrors.ShebaRequestNotPending;
        }

        var changed = change();
        return changed.IsFailure ? changed.Error : Decide(ShebaChangeStatus.Approved, previous, decidedBy, reason, now);
    }

    private Result Decide(ShebaChangeStatus status, string? previous, Guid decidedBy, string reason, DateTimeOffset now)
    {
        Status = status;
        DecidedAt = now;
        DecidedBy = decidedBy;
        PreviousSheba = previous;
        DecisionReason = WithoutAccounts(reason.Trim(), previous);
        Raise(new ShebaChangeDecided(Ids.New(), now, Id, UserId, Kind == DocumentOwner.Restaurant ? "RESTAURANT" : "COURIER",
            status == ShebaChangeStatus.Approved, decidedBy, DecisionReason, Mask(previous), Mask(NewSheba)!));
        return Result.Success();
    }

    // The reason goes into the audit log and an SMS: an account number typed there must not travel along.
    private string WithoutAccounts(string reason, string? previous)
    {
        foreach (var account in new[] { NewSheba, previous })
        {
            if (account is { Length: > 2 })
            {
                reason = reason.Replace(account[2..], "****", StringComparison.Ordinal);
            }
        }

        return reason;
    }

    public static string? Mask(string? sheba) => Sheba.Create(sheba) is { IsSuccess: true } parsed ? parsed.Value.Masked : null;
}

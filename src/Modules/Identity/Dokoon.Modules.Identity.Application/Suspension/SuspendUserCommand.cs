using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Identity.Application.Suspension;

/// <summary>
/// Takes access away from a user: <c>banned</c> suspends, <c>account-deleted</c> deletes (final, the phone is
/// freed). Every session of the user is revoked at once. Sent by the <c>SubjectSuspended</c> consumer
/// (with the event id, for the inbox) and later by admin commands (B-51/B-53, without one).
/// Unknown users succeed with nothing to do, so a stale event is not retried forever.
/// </summary>
public sealed record SuspendUserCommand(Guid UserId, string Reason, Guid? MessageId = null) : ICommand<Result>;

/// <summary>Lifts a ban. A deleted user stays deleted.</summary>
public sealed record ReinstateUserCommand(Guid UserId, Guid? MessageId = null) : ICommand<Result>;

public static class SuspensionConsumers
{
    /// <summary>The inbox consumer names. Stable: they are stored.</summary>
    public const string Suspend = "identity.suspend-user";
    public const string Reinstate = "identity.reinstate-user";
}

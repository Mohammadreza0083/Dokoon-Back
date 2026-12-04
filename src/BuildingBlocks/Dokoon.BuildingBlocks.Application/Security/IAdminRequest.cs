namespace Dokoon.BuildingBlocks.Application.Security;

/// <summary>
/// Marks an admin command or query. <see cref="Behaviors.PermissionBehavior{TMessage, TResponse}"/> checks it
/// before validation runs the handler: deny by default, and the endpoint's policy is only the first gate.
/// </summary>
public interface IAdminRequest
{
    /// <summary>The signed-in user (from the session, set by the endpoint; never from the body).</summary>
    Guid ActorUserId { get; }

    /// <summary>The one permission needed; null means any active admin.</summary>
    string? Permission { get; }
}

/// <summary>Implemented by Identity: is this user an active admin holding the permission?</summary>
public interface IPermissionChecker
{
    Task<bool> HasAsync(Guid userId, string? permission, CancellationToken ct);
}

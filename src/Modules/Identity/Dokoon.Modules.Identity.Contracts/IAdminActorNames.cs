namespace Dokoon.Modules.Identity.Contracts;

public interface IAdminActorNames
{
    /// <summary>Returns an audit display name without disclosing the actor's phone.</summary>
    Task<string> DisplayNameAsync(Guid userId, CancellationToken ct);
}

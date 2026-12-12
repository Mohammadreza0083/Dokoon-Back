// TDD skeleton (E7)
namespace Dokoon.BuildingBlocks.Infrastructure.Realtime;

public sealed record StreamTicketClaim(Guid UserId, Guid ScopeId);

public interface IStreamTicketStore
{
    Task<string> IssueAsync(string audience, Guid userId, Guid scopeId, TimeSpan ttl, CancellationToken ct);
    Task<StreamTicketClaim?> ClaimAsync(string audience, string ticket, CancellationToken ct);
}

public sealed class StreamTicketStore : IStreamTicketStore
{
    public Task<string> IssueAsync(string audience, Guid userId, Guid scopeId, TimeSpan ttl, CancellationToken ct)
        => throw new NotImplementedException();

    public Task<StreamTicketClaim?> ClaimAsync(string audience, string ticket, CancellationToken ct)
        => throw new NotImplementedException();
}

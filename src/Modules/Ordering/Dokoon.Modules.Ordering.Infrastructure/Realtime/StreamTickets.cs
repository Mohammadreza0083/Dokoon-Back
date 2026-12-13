using Dokoon.Modules.Ordering.Application.Realtime;
using SharedTickets = Dokoon.BuildingBlocks.Infrastructure.Realtime;

namespace Dokoon.Modules.Ordering.Infrastructure.Realtime;

/// <summary>
/// Adapts the shared audience-aware ticket store to the restaurant stream port: Ordering always
/// speaks as the <c>restaurant</c> audience, with the restaurant as the ticket's scope.
/// </summary>
internal sealed class RestaurantStreamTicketStore(SharedTickets.IStreamTicketStore tickets) : IStreamTicketStore
{
    private const string Audience = "restaurant";

    public Task<string> IssueAsync(Guid userId, Guid restaurantId, TimeSpan ttl, CancellationToken ct)
        => tickets.IssueAsync(Audience, userId, restaurantId, ttl, ct);

    public async Task<StreamTicketClaim?> ClaimAsync(string ticket, CancellationToken ct)
        => await tickets.ClaimAsync(Audience, ticket, ct) is { } claim
            ? new StreamTicketClaim(claim.UserId, claim.ScopeId)
            : null;
}

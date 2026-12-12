using Dokoon.BuildingBlocks.Infrastructure.Realtime;
using Dokoon.Modules.Dispatch.Application.Realtime;

namespace Dokoon.Modules.Dispatch.Infrastructure;

/// <summary>Adapts the shared audience-aware ticket store to the Application port.</summary>
public sealed class CourierStreamTickets(IStreamTicketStore tickets, TimeProvider clock) : ICourierStreamTickets
{
    public const string Audience = "courier";
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);

    public async Task<CourierStreamTicketDto> IssueAsync(Guid courierUserId, CancellationToken ct)
    {
        var ticket = await tickets.IssueAsync(Audience, courierUserId, courierUserId, Ttl, ct);
        return new CourierStreamTicketDto(ticket, clock.GetUtcNow() + Ttl);
    }

    public async Task<CourierStreamClaim?> ClaimAsync(string ticket, CancellationToken ct)
    {
        var claim = await tickets.ClaimAsync(Audience, ticket, ct);
        return claim is null ? null : new CourierStreamClaim(claim.UserId);
    }
}

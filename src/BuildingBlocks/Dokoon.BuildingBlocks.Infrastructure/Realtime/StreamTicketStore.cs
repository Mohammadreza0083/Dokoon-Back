using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StackExchange.Redis;

namespace Dokoon.BuildingBlocks.Infrastructure.Realtime;

/// <summary>What a claimed ticket grants: the user and the scope (restaurant, courier, ...) it was issued for.</summary>
public sealed record StreamTicketClaim(Guid UserId, Guid ScopeId);

/// <summary>
/// Short-lived, single-use tickets for the realtime streams. A ticket is only valid in the audience
/// that issued it, so a restaurant ticket can never upgrade the courier stream.
/// </summary>
public interface IStreamTicketStore
{
    Task<string> IssueAsync(string audience, Guid userId, Guid scopeId, TimeSpan ttl, CancellationToken ct);

    /// <returns>The claim, or null when the ticket is unknown, already used, expired or of another audience.</returns>
    Task<StreamTicketClaim?> ClaimAsync(string audience, string ticket, CancellationToken ct);
}

/// <summary>
/// Tickets are bearer values in Redis, stored only as their SHA-256 hash under an audience-scoped key
/// and deleted on first use (GETDEL), so a leaked store never yields a usable ticket and a replay
/// upgrades nothing.
/// </summary>
public sealed class StreamTicketStore(IConnectionMultiplexer redis) : IStreamTicketStore
{
    private const string Prefix = "rt:ticket:";
    private const int TicketBytes = 32;

    public async Task<string> IssueAsync(string audience, Guid userId, Guid scopeId, TimeSpan ttl, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(audience);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(ttl, TimeSpan.Zero);
        ct.ThrowIfCancellationRequested();
        var ticket = Convert.ToBase64String(RandomNumberGenerator.GetBytes(TicketBytes))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        await redis.GetDatabase().StringSetAsync(Key(audience, ticket),
            JsonSerializer.Serialize(new StreamTicketClaim(userId, scopeId)), ttl);
        return ticket;
    }

    public async Task<StreamTicketClaim?> ClaimAsync(string audience, string ticket, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(audience);
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrEmpty(ticket))
        {
            return null;
        }

        var value = await redis.GetDatabase().StringGetDeleteAsync(Key(audience, ticket));
        return value.IsNullOrEmpty ? null : JsonSerializer.Deserialize<StreamTicketClaim>(value.ToString());
    }

    private static string Key(string audience, string ticket) => Prefix + audience + ":" + Hash(ticket);

    private static string Hash(string ticket)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ticket)));
}

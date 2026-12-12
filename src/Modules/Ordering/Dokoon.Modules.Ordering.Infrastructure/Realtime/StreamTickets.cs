using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StackExchange.Redis;

namespace Dokoon.Modules.Ordering.Infrastructure.Realtime;

/// <summary>What a ticket grants: one restaurant stream for one manager.</summary>
internal sealed record StreamTicket(Guid UserId, Guid RestaurantId);

/// <summary>
/// Tickets are short-lived bearer values in Redis, stored only as their SHA-256 hash and deleted on
/// first use (GETDEL), so a leaked store never yields a usable ticket and a replay upgrades nothing.
/// </summary>
internal sealed class StreamTicketStore(IConnectionMultiplexer redis)
{
    private const string Prefix = "rt:ticket:";
    private const int TicketBytes = 32;
    private const int MaxTicketLength = 128;

    public async Task<string> IssueAsync(Guid userId, Guid restaurantId, TimeSpan ttl, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var ticket = Convert.ToBase64String(RandomNumberGenerator.GetBytes(TicketBytes))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        await redis.GetDatabase().StringSetAsync(Prefix + Hash(ticket),
            JsonSerializer.Serialize(new StreamTicket(userId, restaurantId)), ttl);
        return ticket;
    }

    /// <returns>The claim, or null when the ticket is unknown, already used or expired.</returns>
    public async Task<StreamTicket?> ClaimAsync(string? ticket, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (ticket is not { Length: > 0 and <= MaxTicketLength })
        {
            return null;
        }

        var value = await redis.GetDatabase().StringGetDeleteAsync(Prefix + Hash(ticket));
        return value.IsNullOrEmpty ? null : JsonSerializer.Deserialize<StreamTicket>(value.ToString());
    }

    private static string Hash(string ticket)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ticket)));
}

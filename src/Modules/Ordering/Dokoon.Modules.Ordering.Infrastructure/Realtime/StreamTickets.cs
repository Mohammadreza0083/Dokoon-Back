using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dokoon.Modules.Ordering.Application.Realtime;
using StackExchange.Redis;

namespace Dokoon.Modules.Ordering.Infrastructure.Realtime;

/// <summary>
/// Tickets are short-lived bearer values in Redis, stored only as their SHA-256 hash and deleted on
/// first use (GETDEL), so a leaked store never yields a usable ticket and a replay upgrades nothing.
/// </summary>
internal sealed class StreamTicketStore(IConnectionMultiplexer redis) : IStreamTicketStore
{
    private const string Prefix = "rt:ticket:";
    private const int TicketBytes = 32;

    public async Task<string> IssueAsync(Guid userId, Guid restaurantId, TimeSpan ttl, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var ticket = Convert.ToBase64String(RandomNumberGenerator.GetBytes(TicketBytes))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        await redis.GetDatabase().StringSetAsync(Prefix + Hash(ticket),
            JsonSerializer.Serialize(new StreamTicketClaim(userId, restaurantId)), ttl);
        return ticket;
    }

    public async Task<StreamTicketClaim?> ClaimAsync(string ticket, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var value = await redis.GetDatabase().StringGetDeleteAsync(Prefix + Hash(ticket));
        return value.IsNullOrEmpty ? null : JsonSerializer.Deserialize<StreamTicketClaim>(value.ToString());
    }

    private static string Hash(string ticket)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ticket)));
}

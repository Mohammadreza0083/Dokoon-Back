using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Dokoon.Modules.Promotions.Infrastructure;

public sealed class FailedLookupCounter(IConnectionMultiplexer redis, IOptions<PromotionsOptions> options)
{
    private const string Increment = """
        local count = redis.call('INCR', KEYS[1])
        if count == 1 then
            redis.call('EXPIRE', KEYS[1], ARGV[1])
        end
        return count
        """;

    public async Task<bool> IsBlockedAsync(Guid userId, CancellationToken ct)
    {
        try
        {
            var count = await redis.GetDatabase().StringGetAsync(Key(userId)).WaitAsync(ct);
            return ((long?)count ?? 0) >= options.Value.FailedLookupLimit;
        }
        catch (RedisException)
        {
            return true;
        }
    }

    public async Task RecordAsync(Guid userId, CancellationToken ct)
    {
        // The first miss starts a fixed window. Increment and expiry must be atomic.
        try
        {
            await redis.GetDatabase().ScriptEvaluateAsync(Increment, [Key(userId)],
                [options.Value.FailedLookupWindowMinutes * 60]).WaitAsync(ct);
        }
        catch (RedisException)
        {
            // This attempt already failed. Subsequent lookups fail closed if Redis is unavailable.
        }
    }

    private static RedisKey Key(Guid userId) => $"promo:fail:{userId:N}";
}

using Dokoon.SharedKernel;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Dokoon.Modules.Promotions.Infrastructure;

public sealed class FailedLookupCounter(IConnectionMultiplexer redis, IOptions<PromotionsOptions> options)
{
    // Pending lookups occupy a slot until the evaluator recognizes an active code.
    // Keep the original fixed-window expiry and accept counters written by older hosts.
    private const string Acquire = """
        local value = redis.call('GET', KEYS[1])
        local window = ARGV[1]
        local count = 0
        if value then
            local separator = string.find(value, ':', 1, true)
            if separator then
                window = string.sub(value, 1, separator - 1)
                count = tonumber(string.sub(value, separator + 1))
            else
                count = tonumber(value)
            end
            if count >= tonumber(ARGV[2]) then
                return false
            end
            redis.call('SET', KEYS[1], window .. ':' .. (count + 1), 'KEEPTTL')
        else
            redis.call('SET', KEYS[1], window .. ':1', 'EX', ARGV[3])
        end
        return window
        """;

    // A lookup that outlives its window must never refund a slot in a newer window.
    private const string Refund = """
        local value = redis.call('GET', KEYS[1])
        local prefix = ARGV[1] .. ':'
        if value and string.sub(value, 1, #prefix) == prefix then
            local count = tonumber(string.sub(value, #prefix + 1))
            redis.call('SET', KEYS[1], prefix .. (count - 1), 'KEEPTTL')
        end
        """;

    public async Task<string?> TryAcquireAsync(Guid userId, CancellationToken ct)
    {
        try
        {
            var result = await redis.GetDatabase().ScriptEvaluateAsync(Acquire, [Key(userId)],
                [Ids.New().ToString("N"), options.Value.FailedLookupLimit, options.Value.FailedLookupWindowMinutes * 60]).WaitAsync(ct);
            return (string?)result;
        }
        catch (RedisException)
        {
            return null;
        }
    }

    public async Task<bool> ReturnAsync(Guid userId, string window, CancellationToken ct)
    {
        try
        {
            await redis.GetDatabase().ScriptEvaluateAsync(Refund, [Key(userId)], [window]).WaitAsync(ct);
            return true;
        }
        catch (RedisException)
        {
            return false;
        }
    }

    private static RedisKey Key(Guid userId) => $"promo:fail:{userId:N}";
}

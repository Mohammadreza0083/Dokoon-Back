using System.Text.Json;
using Dokoon.Modules.Ordering.Application.Checkout;
using Dokoon.Modules.Ordering.Domain;
using Dokoon.SharedKernel;
using StackExchange.Redis;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class CheckoutQuoteStore(IConnectionMultiplexer redis) : ICheckoutQuoteStore
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    public async Task<CheckoutQuoteVersion?> FindAsync(Guid userId, string quoteId, CancellationToken ct)
    {
        if (!Guid.TryParseExact(quoteId, "N", out var id))
        {
            return null;
        }

        try
        {
            var stored = await redis.GetDatabase().StringGetAsync(Key(userId, id)).WaitAsync(ct);
            return stored.IsNull ? null : JsonSerializer.Deserialize<CheckoutQuoteVersion>(stored.ToString());
        }
        catch (RedisException)
        {
            return null;
        }
    }

    public async Task<Result<CheckoutQuote>> IssueAsync(Guid userId, CheckoutDraft draft, CheckoutQuote quote, CancellationToken ct)
    {
        var id = Ids.New();
        var version = JsonSerializer.Serialize(CheckoutQuoteVersion.From(draft, quote));
        try
        {
            return await redis.GetDatabase().StringSetAsync(Key(userId, id), version, Lifetime).WaitAsync(ct)
                ? quote with { QuoteId = id.ToString("N") }
                : OrderingErrors.CheckoutQuoteUnavailable;
        }
        catch (RedisException)
        {
            return OrderingErrors.CheckoutQuoteUnavailable;
        }
    }

    private static RedisKey Key(Guid userId, Guid quoteId) => $"ordering:quote:{userId:N}:{quoteId:N}";
}

using System.Text.Json;
using Dokoon.Modules.Ordering.Application.RestaurantOrders;
using Dokoon.Modules.Ordering.Domain;
using Dokoon.SharedKernel;
using StackExchange.Redis;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class CourierRescueQuoteStore(IConnectionMultiplexer redis) : ICourierRescueQuoteStore
{
    public async Task<Result> IssueAsync(CourierRescueQuote quote, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(quote);
        try
        {
            return await redis.GetDatabase().StringSetAsync(Key(quote.RestaurantId, Guid.ParseExact(quote.View.QuoteId, "N")),
                JsonSerializer.Serialize(quote), TimeSpan.FromMinutes(5)).WaitAsync(ct)
                ? Result.Success() : OrderingErrors.CheckoutQuoteUnavailable;
        }
        catch (RedisException)
        {
            return OrderingErrors.CheckoutQuoteUnavailable;
        }
    }

    public async Task<CourierRescueQuote?> FindAsync(Guid restaurantId, Guid quoteId, CancellationToken ct)
    {
        try
        {
            var stored = await redis.GetDatabase().StringGetAsync(Key(restaurantId, quoteId)).WaitAsync(ct);
            return stored.IsNull ? null : JsonSerializer.Deserialize<CourierRescueQuote>(stored.ToString());
        }
        catch (RedisException)
        {
            return null;
        }
    }

    private static RedisKey Key(Guid restaurantId, Guid quoteId) => $"ordering:rescue-quote:{restaurantId:N}:{quoteId:N}";
}

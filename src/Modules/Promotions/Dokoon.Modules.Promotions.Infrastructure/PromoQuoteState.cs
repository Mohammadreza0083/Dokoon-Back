using System.Security.Cryptography;
using System.Text;
using Dokoon.Modules.Promotions.Contracts;
using Dokoon.Modules.Promotions.Domain.Promos;
using StackExchange.Redis;

namespace Dokoon.Modules.Promotions.Infrastructure;

public sealed class PromoQuoteState(IConnectionMultiplexer redis) : IPromoQuoteState
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    public async Task<bool> TryRememberAsync(Guid customerId, Guid restaurantId, string code, long? discount, CancellationToken ct)
    {
        if (Key(customerId, restaurantId, code) is not { } key)
        {
            return discount is null;
        }

        try
        {
            var database = redis.GetDatabase();
            if (discount is { } accepted)
            {
                return await database.StringSetAsync(key, accepted, Lifetime).WaitAsync(ct);
            }

            await database.KeyDeleteAsync(key).WaitAsync(ct);
            return true;
        }
        catch (RedisException)
        {
            return false;
        }
    }

    public async Task<bool> HasDiscountChangedAsync(Guid customerId, Guid restaurantId, string code, long? discount, CancellationToken ct)
    {
        if (Key(customerId, restaurantId, code) is not { } key)
        {
            return false;
        }

        try
        {
            var quote = await redis.GetDatabase().StringGetAsync(key).WaitAsync(ct);
            return !quote.IsNull && (discount is null || !quote.TryParse(out long remembered) || remembered != discount);
        }
        catch (RedisException)
        {
            return true;
        }
    }

    private static RedisKey? Key(Guid customerId, Guid restaurantId, string code)
    {
        var normalized = code.Length <= PromoCode.MaxInputLength ? PromoCode.NormalizeInput(code) : string.Empty;
        if (!PromoCode.HasValidFormat(normalized))
        {
            return null;
        }

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
        return $"promo:quote:{customerId:N}:{restaurantId:N}:{hash}";
    }
}

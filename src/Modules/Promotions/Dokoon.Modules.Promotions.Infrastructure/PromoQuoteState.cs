using System.Security.Cryptography;
using System.Text;
using Dokoon.Modules.Promotions.Contracts;
using Dokoon.Modules.Promotions.Domain.Promos;
using StackExchange.Redis;

namespace Dokoon.Modules.Promotions.Infrastructure;

public sealed class PromoQuoteState(IConnectionMultiplexer redis) : IPromoQuoteState
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    public async Task RememberAsync(Guid customerId, Guid restaurantId, string code, long? discount, CancellationToken ct)
    {
        if (Key(customerId, restaurantId, code) is not { } key)
        {
            return;
        }

        var database = redis.GetDatabase();
        if (discount is { } accepted)
        {
            await database.StringSetAsync(key, accepted, Lifetime).WaitAsync(ct);
        }
        else
        {
            await database.KeyDeleteAsync(key).WaitAsync(ct);
        }
    }

    public async Task<bool> HasDiscountChangedAsync(Guid customerId, Guid restaurantId, string code, long? discount, CancellationToken ct)
    {
        if (Key(customerId, restaurantId, code) is not { } key)
        {
            return false;
        }

        var quote = await redis.GetDatabase().StringGetAsync(key).WaitAsync(ct);
        return !quote.IsNull && (discount is null || (long)quote != discount);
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

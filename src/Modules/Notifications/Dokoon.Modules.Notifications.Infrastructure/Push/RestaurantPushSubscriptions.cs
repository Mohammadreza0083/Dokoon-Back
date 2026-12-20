using System.Security.Cryptography;
using System.Text;
using Dokoon.Modules.Notifications.Application.PushSubscriptions;
using Dokoon.Modules.Notifications.Domain;
using Dokoon.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Notifications.Infrastructure.Push;

public sealed class NotificationTargetProtector(IDataProtectionProvider protection, IConfiguration configuration)
{
    private readonly IDataProtector _protector = protection.CreateProtector("Dokoon.Notifications.RestaurantPush.v1");

    public string Protect(string token) => _protector.Protect(token);
    public string Unprotect(string token) => _protector.Unprotect(token);

    public string Hash(string purpose, string target)
    {
        var value = configuration["Customers:PushTokenHashKey"];
        var key = Convert.FromBase64String(value ?? "");
        try
        {
            if (key.Length < 32)
            {
                throw new InvalidOperationException("A push target hash key is required.");
            }

            return Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(purpose + "\0" + target)));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }
}

public sealed class RestaurantPushSubscriptions(NotificationsDbContext db, NotificationTargetProtector protector,
    IOptions<NotificationsOptions> options, TimeProvider clock) : IRestaurantPushSubscriptions
{
    public bool IsValid(string provider, string token)
        => provider is "fcm" || (provider is "webpush" && WebPushSubscription.Parse(token, options.Value.WebPush) is not null);

    public async Task RegisterAsync(Guid restaurantId, Guid managerId, string provider, string token, CancellationToken ct)
    {
        var hashTarget = token;
        if (provider == "webpush")
        {
            var subscription = WebPushSubscription.Parse(token, options.Value.WebPush)
                ?? throw new InvalidOperationException("A valid Web Push subscription is required.");
            hashTarget = subscription.ToCanonicalToken();
        }

        var hash = protector.Hash("restaurant", hashTarget);
        var cipher = protector.Protect(token);
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({restaurantId.ToString("D")}, 1))", ct);
        var row = await db.PushSubscriptions.SingleOrDefaultAsync(item =>
            item.RestaurantId == restaurantId && item.TokenHash == hash, ct);
        var now = clock.GetUtcNow();
        if (row is null)
        {
            db.PushSubscriptions.Add(PushSubscription.Register(restaurantId, managerId, provider, hash, cipher, now));
        }
        else
        {
            row.Refresh(managerId, provider, cipher, now);
        }

        await db.SaveChangesAsync(ct);
        var oldRows = db.PushSubscriptions.Where(item => item.RestaurantId == restaurantId)
            .OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id)
            .Skip(options.Value.MaxPushSubscriptionsPerRestaurant).Select(item => item.Id);
        await db.PushSubscriptions.Where(item => oldRows.Contains(item.Id)).ExecuteDeleteAsync(ct);
        if (transaction is not null)
        {
            await transaction.CommitAsync(ct);
        }
    }
}

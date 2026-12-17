using Dokoon.Modules.Customers.Application.Abstractions;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Customers.Domain.Profiles;
using Dokoon.Modules.Customers.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Customers.Infrastructure;

public sealed class NotificationDirectory(CustomersDbContext db, IPushTokenProtector protector)
    : IPushDeviceDirectory, ICustomerNotificationPreferences, ICustomerNames
{
    public async Task<IReadOnlyList<PushTarget>> ForUserAsync(Guid userId, CancellationToken ct)
    {
        var devices = await db.Devices.Where(device => device.UserId == userId)
            .Select(device => new { device.Channel, device.TokenHash, device.TokenCipher }).ToListAsync(ct);
        return devices.Select(device => new PushTarget(
            device.Channel, device.TokenHash, protector.Unprotect(device.TokenCipher))).ToArray();
    }

    public async Task RemoveAsync(string tokenHash, CancellationToken ct)
        => await db.Devices.Where(device => device.TokenHash == tokenHash).ExecuteDeleteAsync(ct);

    public async Task<bool> OrdersEnabledAsync(Guid userId, CancellationToken ct)
        => await db.Settings.Where(setting => setting.Id == userId)
            .Select(setting => (bool?)setting.NotifyOrders).SingleOrDefaultAsync(ct)
            ?? CustomerSettings.Default(userId).NotifyOrders;

    public async Task<string> ReviewerNameAsync(Guid userId, CancellationToken ct)
    {
        var name = await db.Profiles.Where(profile => profile.Id == userId && profile.DeletedAt == null)
            .Select(profile => profile.Name).SingleOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }

        foreach (var index in Enumerable.Range(0, name.Length))
        {
            if (char.IsWhiteSpace(name[index]))
            {
                return name[..index];
            }
        }

        return name;
    }
}

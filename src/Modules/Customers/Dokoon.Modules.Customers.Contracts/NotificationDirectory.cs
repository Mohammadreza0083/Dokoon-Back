namespace Dokoon.Modules.Customers.Contracts;

public sealed record PushTarget(string Channel, string TokenHash, string Token)
{
    public override string ToString() => nameof(PushTarget);
}

public interface IPushDeviceDirectory
{
    Task<IReadOnlyList<PushTarget>> ForUserAsync(Guid userId, CancellationToken ct);
    Task RemoveAsync(string tokenHash, CancellationToken ct);
}

public interface ICustomerNotificationPreferences
{
    Task<bool> OrdersEnabledAsync(Guid userId, CancellationToken ct);
}

public interface ICustomerNames
{
    Task<string> ReviewerNameAsync(Guid userId, CancellationToken ct);
}

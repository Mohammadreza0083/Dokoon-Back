using Dokoon.SharedKernel;

namespace Dokoon.Modules.Finance.Domain;

public sealed class DebtPayment
{
    private DebtPayment() { }

    public Guid Id { get; private set; }
    public Guid PaymentId { get; private set; }
    public Guid RestaurantId { get; private set; }
    public Guid CityId { get; private set; }
    public long Amount { get; private set; }
    public DateTimeOffset PaidAt { get; private set; }
    public Guid? StatementId { get; private set; }

    public static DebtPayment Record(Guid paymentId, Guid restaurantId, Guid cityId, long amount, DateTimeOffset paidAt)
        => new()
        {
            Id = Ids.New(),
            PaymentId = paymentId,
            RestaurantId = restaurantId,
            CityId = cityId,
            Amount = amount,
            PaidAt = paidAt,
        };

    public void IncludeIn(Guid statementId) => StatementId ??= statementId;
}

public sealed record CityDebt(Guid CityId, long Outstanding);

public static class DebtPaymentAllocation
{
    public static IReadOnlyDictionary<Guid, long> Allocate(long amount, IReadOnlyCollection<CityDebt> balances, Guid fallbackCity)
    {
        ArgumentNullException.ThrowIfNull(balances);
        var cities = balances.OrderByDescending(balance => balance.Outstanding).ThenBy(balance => balance.CityId).ToArray();
        var first = cities.FirstOrDefault()?.CityId ?? fallbackCity;
        var allocations = new Dictionary<Guid, long>();
        var remaining = amount;
        foreach (var balance in cities)
        {
            var allocation = Math.Min(remaining, Math.Max(0, balance.Outstanding));
            if (allocation > 0)
            {
                allocations.Add(balance.CityId, allocation);
                remaining -= allocation;
            }
        }

        if (remaining > 0)
        {
            allocations[first] = allocations.GetValueOrDefault(first) + remaining;
        }

        return allocations;
    }
}

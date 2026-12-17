// TDD skeleton (E9)
using Dokoon.Modules.Promotions.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Promotions.Domain.Promos;

public sealed class PromoCode : AggregateRoot<Guid>
{
    public string Code { get; private set; } = string.Empty;
    public string Kind { get; private set; } = string.Empty;
    public long Value { get; private set; }
    public long? MaxDiscount { get; private set; }
    public long MinItemsTotal { get; private set; }
    public DateTimeOffset StartsAt { get; private set; }
    public DateTimeOffset EndsAt { get; private set; }
    public int? TotalLimit { get; private set; }
    public int PerUserLimit { get; private set; } = 1;
    public bool FirstOrderOnly { get; private set; }
    public Guid[] RestaurantIds { get; private set; } = [];
    public Guid[] CityIds { get; private set; } = [];
    public string Visibility { get; private set; } = "hidden";
    public string Title { get; private set; } = string.Empty;
    public string Sub { get; private set; } = string.Empty;
    public string Badge { get; private set; } = string.Empty;
    public string FundedBy { get; private set; } = "platform";
    public bool Active { get; private set; }

    public static string NormalizeInput(string raw) => throw new NotImplementedException();

    public Result<long> Evaluate(PromoContext context, int activeTotal, int activeForUser, DateTimeOffset now)
        => throw new NotImplementedException();

    public long DiscountFor(long itemsTotal) => throw new NotImplementedException();
}

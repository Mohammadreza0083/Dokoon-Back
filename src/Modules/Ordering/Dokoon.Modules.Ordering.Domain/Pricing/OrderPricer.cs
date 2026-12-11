// TDD skeleton (E6)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Domain.Pricing;

public sealed record CartRestaurant(Guid Id, bool AllowExtras, long DeliveryFee);
public sealed record MenuItem(Guid Id, Guid RestaurantId, string Title, long Price, bool Available, IReadOnlyList<OptionGroup> Groups);
public sealed record OptionGroup(Guid Id, int Min, int Max, IReadOnlyList<MenuOption> Options);
public sealed record MenuOption(Guid Id, string Title, long PriceDelta, bool Available = true);
public sealed record DraftLine(Guid FoodId, int Qty, IReadOnlyList<Guid> OptionIds);
public sealed record PricedLine(Guid FoodId, string Title, int Qty, long UnitPrice, long Total, bool Available, IReadOnlyList<Guid> OptionIds);
public sealed record PricedCart(IReadOnlyList<PricedLine> Lines, long ItemsTotal, long DeliveryFee, long Discount, long Total);

public static class OrderPricer
{
    public static Result<PricedCart> Price(CartRestaurant restaurant, IReadOnlyList<MenuItem> menu,
        IReadOnlyList<DraftLine> lines, long discount) => throw new NotImplementedException();
}

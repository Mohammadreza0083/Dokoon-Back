using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Domain.Pricing;

public sealed record CartRestaurant(Guid Id, bool AllowExtras, long DeliveryFee);
public sealed record MenuItem(Guid Id, Guid RestaurantId, string Title, long Price, bool Available, IReadOnlyList<OptionGroup> Groups);
public sealed record OptionGroup(Guid Id, int Min, int Max, IReadOnlyList<MenuOption> Options);
public sealed record MenuOption(Guid Id, string Title, long PriceDelta, bool Available = true);
public sealed record DraftLine(Guid FoodId, int Qty, IReadOnlyList<Guid> OptionIds);
public sealed record PricedLine(Guid FoodId, string Title, int Qty, long UnitPrice, long Total, bool Available, IReadOnlyList<Guid> OptionIds,
    IReadOnlyList<PricedOption>? Options = null);
public sealed record PricedOption(Guid Id, string Title, long PriceDelta);
public sealed record PricedCart(IReadOnlyList<PricedLine> Lines, long ItemsTotal, long DeliveryFee, long Discount, long Total);

/// <summary>
/// Pure cart pricing: the server's menu snapshot is the only price source. A line whose food or
/// selected option is unavailable stays in <see cref="PricedCart.Lines"/> but out of the totals.
/// </summary>
public static class OrderPricer
{
    /// <summary>Carts have no line or quantity limit (owner decision 14), so a total that does not fit is refused.</summary>
    public static Result<PricedCart> Price(CartRestaurant restaurant, IReadOnlyList<MenuItem> menu,
        IReadOnlyList<DraftLine> lines, long discount)
    {
        try
        {
            return PriceLines(restaurant, menu, lines, discount);
        }
        catch (OverflowException)
        {
            return CommonErrors.BadRequest;
        }
    }

    private static Result<PricedCart> PriceLines(CartRestaurant restaurant, IReadOnlyList<MenuItem> menu,
        IReadOnlyList<DraftLine> lines, long discount)
    {
        ArgumentNullException.ThrowIfNull(restaurant);
        ArgumentNullException.ThrowIfNull(menu);
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0 || discount < 0)
        {
            return CommonErrors.BadRequest;
        }

        var byId = menu.GroupBy(item => item.Id).ToDictionary(group => group.Key, group => group.First());
        var priced = new List<PricedLine>(lines.Count);
        foreach (var line in lines)
        {
            if (line.Qty < 1)
            {
                return CommonErrors.BadRequest;
            }

            // A food of another restaurant is answered like a missing one, so its existence does not leak.
            if (!byId.TryGetValue(line.FoodId, out var item) || item.RestaurantId != restaurant.Id)
            {
                return OrderingErrors.ItemUnavailable;
            }

            var selected = line.OptionIds ?? [];
            if (selected.Distinct().Count() != selected.Count)
            {
                return OrderingErrors.OptionInvalid();
            }

            var groups = ExistingGroups(item, restaurant.AllowExtras);
            var chosen = new List<MenuOption>(selected.Count);
            foreach (var optionId in selected)
            {
                var group = groups.SingleOrDefault(g => g.Options.Any(o => o.Id == optionId));
                if (group is null)
                {
                    return OrderingErrors.OptionInvalid();
                }

                chosen.Add(group.Options.Single(o => o.Id == optionId));
            }

            foreach (var group in groups)
            {
                var count = selected.Count(id => group.Options.Any(o => o.Id == id));
                if (count < group.Min || count > group.Max)
                {
                    return OrderingErrors.OptionInvalid(group.Id);
                }
            }

            var unitPrice = item.Price + chosen.Sum(option => option.PriceDelta);
            priced.Add(new PricedLine(item.Id, item.Title, line.Qty, unitPrice, checked(unitPrice * line.Qty),
                item.Available && chosen.All(option => option.Available), selected.ToArray(),
                chosen.Select(option => new PricedOption(option.Id, option.Title, option.PriceDelta)).ToArray()));
        }

        var itemsTotal = priced.Where(line => line.Available).Sum(line => line.Total);
        var total = checked(itemsTotal + restaurant.DeliveryFee - discount);
        return total < 0
            ? CommonErrors.BadRequest
            : new PricedCart(priced, itemsTotal, restaurant.DeliveryFee, discount, total);
    }

    /// <summary>When extras are disabled, a group that offers any paid option does not exist.</summary>
    private static OptionGroup[] ExistingGroups(MenuItem item, bool allowExtras)
        => item.Groups.Where(group => allowExtras || group.Options.All(option => option.PriceDelta == 0)).ToArray();
}

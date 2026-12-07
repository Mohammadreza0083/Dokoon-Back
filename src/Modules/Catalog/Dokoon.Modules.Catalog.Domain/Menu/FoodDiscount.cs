using Dokoon.SharedKernel;

namespace Dokoon.Modules.Catalog.Domain.Menu;

public enum DiscountLabel
{
    Special,
    Festival,
}

/// <summary>What the panel sends (FoodInput.discount).</summary>
public sealed record DiscountInput(long Price, DiscountLabel Label, DateTimeOffset? EndsAt);

/// <summary>
/// Per-food discount (B-25, D-131): only the base price is discounted, never options. It starts at once
/// and stops counting at <see cref="EndsAt"/>.
/// </summary>
public sealed record FoodDiscount
{
    public const int MinPercent = 1;
    public const int MaxPercent = 90;

    private FoodDiscount(long price, DiscountLabel label, DateTimeOffset? endsAt)
    {
        Price = price;
        Label = label;
        EndsAt = endsAt;
    }

    public long Price { get; }
    public DiscountLabel Label { get; }
    public DateTimeOffset? EndsAt { get; }

    /// <summary>
    /// <c>DISCOUNT_INVALID</c> unless 1 &lt;= price &lt; basePrice, the percent off is 1..90, and endsAt is
    /// null or after <paramref name="now"/>.
    /// </summary>
    public static Result<FoodDiscount> Create(long basePrice, DiscountInput input, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Price < 1 || input.Price >= basePrice || !Enum.IsDefined(input.Label) || input.EndsAt <= now
            || PercentOff(basePrice, input.Price) is < MinPercent or > MaxPercent)
        {
            return CatalogErrors.DiscountInvalid;
        }

        return new FoodDiscount(input.Price, input.Label, input.EndsAt?.ToUniversalTime());
    }

    /// <summary>floor((basePrice - price) * 100 / basePrice).</summary>
    public static int PercentOff(long basePrice, long price)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(basePrice);
        return (int)Math.Floor(((decimal)basePrice - price) * 100 / basePrice);
    }

    /// <summary>No end, or the end is still ahead.</summary>
    public bool IsActiveAt(DateTimeOffset now) => EndsAt is null || EndsAt > now;
}

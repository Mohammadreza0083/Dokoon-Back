// TDD skeleton (E4): signatures only; FoodDiscountTests define the behavior.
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
    public static Result<FoodDiscount> Create(long basePrice, DiscountInput input, DateTimeOffset now) => throw new NotImplementedException();

    /// <summary>floor((basePrice - price) * 100 / basePrice).</summary>
    public static int PercentOff(long basePrice, long price) => throw new NotImplementedException();

    /// <summary>No end, or the end is still ahead.</summary>
    public bool IsActiveAt(DateTimeOffset now) => throw new NotImplementedException();
}

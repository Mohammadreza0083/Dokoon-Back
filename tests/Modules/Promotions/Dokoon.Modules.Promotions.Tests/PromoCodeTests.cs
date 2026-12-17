using Dokoon.Modules.Promotions.Contracts;
using Dokoon.Modules.Promotions.Domain.Promos;

namespace Dokoon.Modules.Promotions.Tests;

public sealed class PromoCodeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("percent", 20, 50_000L, 300_000, 50_000)]
    [InlineData("fixed", 30_000, null, 20_000, 20_000)]
    [InlineData("percent", 100, null, long.MaxValue, long.MaxValue)]
    public void Discount_is_capped_and_handles_the_full_toman_range(string kind, long value, long? cap, long total, long expected)
        => Promo(kind, value, cap, Now.AddDays(1)).DiscountFor(total).ShouldBe(expected);

    [Fact]
    public void Expiration_precedes_scope_and_user_limit()
    {
        var promo = Promo("fixed", 10, null, Now);
        Set(promo, nameof(PromoCode.RestaurantIds), new[] { Guid.NewGuid() });
        promo.Evaluate(new PromoContext(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 100, false), 1, 1, Now)
            .Error.Code.ShouldBe("PROMO_EXPIRED");
    }

    [Fact]
    public void The_customer_limit_applies_at_equality()
        => Promo("fixed", 10, null, Now.AddDays(1))
            .Evaluate(new PromoContext(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 100, false), 1, 1, Now)
            .Error.Code.ShouldBe("PROMO_USER_LIMIT");

    [Fact]
    public void Normalization_trims_and_folds_persian_digits_and_case()
        => PromoCode.NormalizeInput(" w\u06F1 ").ShouldBe("W1");

    private static PromoCode Promo(string kind, long value, long? cap, DateTimeOffset end)
    {
        var promo = new PromoCode();
        Set(promo, nameof(PromoCode.Active), true);
        Set(promo, nameof(PromoCode.Kind), kind);
        Set(promo, nameof(PromoCode.Value), value);
        Set(promo, nameof(PromoCode.MaxDiscount), cap);
        Set(promo, nameof(PromoCode.StartsAt), Now.AddDays(-1));
        Set(promo, nameof(PromoCode.EndsAt), end);
        return promo;
    }

    private static void Set(PromoCode promo, string property, object? value)
        => typeof(PromoCode).GetProperty(property)!.SetValue(promo, value);
}

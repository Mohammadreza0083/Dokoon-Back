namespace Dokoon.SharedKernel.Tests;

public sealed class MoneyTests
{
    [Fact] public void Holds_whole_toman() => Money.FromToman(1000).Toman.ShouldBe(1000L);
    [Fact] public void Zero_is_zero() => Money.Zero.Toman.ShouldBe(0L);
    [Fact] public void Negative_is_rejected() => Should.Throw<ArgumentOutOfRangeException>(() => Money.FromToman(-1));
    [Fact] public void Adds() => (Money.FromToman(1500) + Money.FromToman(500)).ShouldBe(Money.FromToman(2000));
    [Fact] public void Subtracts() => (Money.FromToman(1500) - Money.FromToman(500)).ShouldBe(Money.FromToman(1000));
    [Fact] public void Subtracting_below_zero_throws() => Should.Throw<InvalidOperationException>(() => Money.FromToman(1) - Money.FromToman(2));
    [Fact] public void Multiplies_by_quantity() => (Money.FromToman(1200) * 3).ShouldBe(Money.FromToman(3600));
    [Fact] public void Negative_quantity_throws() => Should.Throw<ArgumentOutOfRangeException>(() => Money.FromToman(1) * -1);
    [Fact] public void Overflow_throws() => Should.Throw<OverflowException>(() => Money.FromToman(long.MaxValue) + Money.FromToman(1));
    [Fact] public void Compares() => (Money.FromToman(1) < Money.FromToman(2)).ShouldBeTrue();
}

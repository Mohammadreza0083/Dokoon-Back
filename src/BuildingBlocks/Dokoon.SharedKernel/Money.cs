namespace Dokoon.SharedKernel;

/// <summary>Whole Iranian tomans. Never negative, never fractional.</summary>
public readonly record struct Money : IComparable<Money>
{
    private Money(long toman) => Toman = toman;

    public long Toman { get; }
    public static Money Zero => default;

    public static Money FromToman(long toman)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(toman);
        return new Money(toman);
    }

    public static Money operator +(Money a, Money b) => new(checked(a.Toman + b.Toman));

    public static Money operator -(Money a, Money b)
        => a.Toman >= b.Toman ? new Money(a.Toman - b.Toman) : throw new InvalidOperationException("Money cannot go below zero.");

    public static Money operator *(Money a, int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(quantity);
        return new Money(checked(a.Toman * quantity));
    }

    public static bool operator <(Money a, Money b) => a.Toman < b.Toman;
    public static bool operator >(Money a, Money b) => a.Toman > b.Toman;
    public static bool operator <=(Money a, Money b) => a.Toman <= b.Toman;
    public static bool operator >=(Money a, Money b) => a.Toman >= b.Toman;

    public int CompareTo(Money other) => Toman.CompareTo(other.Toman);
}

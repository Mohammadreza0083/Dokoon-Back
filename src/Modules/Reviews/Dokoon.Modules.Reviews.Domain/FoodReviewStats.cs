namespace Dokoon.Modules.Reviews.Domain;

public sealed class FoodReviewStats
{
    public Guid FoodId { get; private set; }
    public int Count { get; private set; }
    public long Sum { get; private set; }
    public int S1 { get; private set; }
    public int S2 { get; private set; }
    public int S3 { get; private set; }
    public int S4 { get; private set; }
    public int S5 { get; private set; }
    public long Revision { get; private set; }

    public double Average => Count == 0 ? 0 : Math.Round((double)Sum / Count, 1);
    public IReadOnlyList<int> Distribution => [S5, S4, S3, S2, S1];

    public void Apply(int stars, int delta)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(stars, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(stars, 5);
        if (delta is not (-1 or 1))
        {
            throw new ArgumentOutOfRangeException(nameof(delta), "A review adds or removes one rating.");
        }
        if (Distribution[5 - stars] + delta < 0)
        {
            throw new InvalidOperationException("A rating cannot be removed from an empty bucket.");
        }

        switch (stars)
        {
            case 1: S1 += delta; break;
            case 2: S2 += delta; break;
            case 3: S3 += delta; break;
            case 4: S4 += delta; break;
            case 5: S5 += delta; break;
        }

        Count += delta;
        Sum += stars * delta;
        Revision++;
    }
}

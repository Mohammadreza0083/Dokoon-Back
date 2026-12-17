// TDD skeleton (E9)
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

    public double Average => throw new NotImplementedException();
    public IReadOnlyList<int> Distribution => throw new NotImplementedException();

    public void Apply(int stars, int delta) => throw new NotImplementedException();
}

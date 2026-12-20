// TDD skeleton (E9)
namespace Dokoon.Modules.Reviews.Domain;

public sealed record ReviewFlags(bool BannedTerm, bool Phone, bool Link)
{
    public bool Any => throw new NotImplementedException();
}

public static class ReviewTextFilter
{
    public static ReviewFlags Inspect(string? text, IReadOnlyCollection<string> normalizedBannedTerms)
        => throw new NotImplementedException();
}

namespace Dokoon.Modules.Reviews.Application.Abstractions;

public interface IBannedTerms
{
    Task<IReadOnlyCollection<string>> GetAsync(CancellationToken ct);
}

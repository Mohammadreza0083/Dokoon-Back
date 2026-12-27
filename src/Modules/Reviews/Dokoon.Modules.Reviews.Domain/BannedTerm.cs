namespace Dokoon.Modules.Reviews.Domain;

public sealed record ModerationSettings(int Id, bool AutoApprove);
public sealed record ModerationDecision(Guid Id, Guid ReviewId, Guid ActorId, string Reason, ReviewStatus Status, DateTimeOffset CreatedAt);

public sealed class BannedTerm
{
    public BannedTerm() { }
    public BannedTerm(string term) => Term = term;

    public string Term { get; private set; } = string.Empty;
}

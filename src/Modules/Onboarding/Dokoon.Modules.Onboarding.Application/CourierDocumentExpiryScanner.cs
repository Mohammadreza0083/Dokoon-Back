using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Onboarding.Application;

/// <summary>
/// Partner-facing dates use Tehran local time. Catalog keeps its own copy (a module may not reference
/// another module's domain), so this is the Onboarding one.
/// </summary>
public static class OnboardingTime
{
    public static TimeZoneInfo Tehran { get; } = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");

    public static DateOnly Today(DateTimeOffset utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, Tehran).DateTime);
}

public sealed record ExpiringCourierDocument(Guid UserId, Guid DocTypeId, DateOnly ExpiresAt, string? LastNotice);

public interface ICourierDocumentExpiryStore
{
    /// <summary>Approved courier documents whose expiry is on or before <paramref name="through"/>.</summary>
    Task<IReadOnlyList<ExpiringCourierDocument>> ApprovedExpiringByAsync(DateOnly through, CancellationToken ct);

    /// <summary>
    /// Stores the notice stage on the row and publishes the event through the outbox, once: when the
    /// stage is already stored (another instance, a restart) nothing is published again.
    /// </summary>
    Task RecordNoticeAsync(CourierDocumentExpiring notice, CancellationToken ct);
}

/// <summary>
/// Daily scan of approved courier documents: one notice at 30 days, one at 7 days and one after expiry.
/// A document is valid through its expiry date, so the expired notice comes on the following day.
/// It never changes a courier or document status: expiry is only a warning (owner decision).
/// </summary>
public sealed class CourierDocumentExpiryScanner(ICourierDocumentExpiryStore store, TimeProvider clock)
{
    public const int WarningDays = 30;
    public const int FinalWarningDays = 7;

    public async Task ScanOnceAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        // A courier's document dates are civil dates in Tehran, not UTC: around midnight they differ.
        var today = OnboardingTime.Today(now);
        var documents = await store.ApprovedExpiringByAsync(today.AddDays(WarningDays), ct);
        foreach (var document in documents)
        {
            var stage = StageFor(today, document.ExpiresAt);
            if (stage is null || Rank(stage) <= Rank(document.LastNotice))
            {
                // Already announced, or a scan jumped past a stage: only the current notice is sent.
                continue;
            }

            await store.RecordNoticeAsync(
                new CourierDocumentExpiring(Ids.New(), now, document.UserId, document.DocTypeId, document.ExpiresAt, stage), ct);
        }
    }

    private static string? StageFor(DateOnly today, DateOnly expiresAt)
        => expiresAt < today ? "expired"
            : expiresAt <= today.AddDays(FinalWarningDays) ? "7d"
            : expiresAt <= today.AddDays(WarningDays) ? "30d"
            : null;

    private static int Rank(string? stage) => stage switch
    {
        "30d" => 1,
        "7d" => 2,
        "expired" => 3,
        _ => 0,
    };
}

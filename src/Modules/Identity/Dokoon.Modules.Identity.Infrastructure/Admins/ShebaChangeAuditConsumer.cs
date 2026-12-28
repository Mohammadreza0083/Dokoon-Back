using System.Text.Encodings.Web;
using System.Text.Json;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Inbox;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.Modules.Onboarding.Contracts;

namespace Dokoon.Modules.Identity.Infrastructure.Admins;

public sealed record ShebaChangeAuditBefore(string? Sheba);
public sealed record ShebaChangeAuditAfter(string? Sheba, string Requested, string Kind, string Reason);
public sealed record ShebaChangeAudit(ShebaChangeAuditBefore Before, ShebaChangeAuditAfter After);

/// <summary>
/// Audits a Sheba decision from the Onboarding outbox: the event commits with the decision, and the inbox row
/// commits with the audit entry, so there is exactly one entry for every committed decision.
/// </summary>
public sealed class ShebaChangeAuditConsumer(IdentityDbContext db, InboxGuard<IdentityDbContext> inbox)
    : IIntegrationEventConsumer<ShebaChangeDecided>
{
    private const int DetailsMaxLength = 2000;

    // The column is short; the default encoder would write six characters for every Persian letter.
    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public async Task HandleAsync(ShebaChangeDecided integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (!await inbox.TryMarkProcessedAsync(integrationEvent.EventId, nameof(ShebaChangeAuditConsumer), ct))
        {
            return;
        }

        db.AuditEntries.Add(AuditEntry.Record(integrationEvent.DecidedBy,
            integrationEvent.Approved ? "sheba.change.approved" : "sheba.change.rejected", "sheba-request",
            integrationEvent.RequestId.ToString(), Details(integrationEvent), integrationEvent.OccurredAt));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    internal static string Details(ShebaChangeDecided decided)
    {
        var details = Serialize(decided, decided.Reason);

        // Characters that JSON must escape can still outgrow the column. The full reason stays on the request itself.
        return details.Length <= DetailsMaxLength ? details : Serialize(decided, decided.Reason[..200]);
    }

    private static string Serialize(ShebaChangeDecided decided, string reason)
        => JsonSerializer.Serialize(new ShebaChangeAudit(new ShebaChangeAuditBefore(decided.PreviousShebaMasked),
            new ShebaChangeAuditAfter(decided.Approved ? decided.NewShebaMasked : decided.PreviousShebaMasked,
                decided.NewShebaMasked, decided.Kind, reason)), Json);
}

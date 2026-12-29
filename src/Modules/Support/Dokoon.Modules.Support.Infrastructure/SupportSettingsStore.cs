using System.Text.Json;
using Dokoon.Modules.Support.Application;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Support.Infrastructure;

public sealed record SupportRevision(Guid Id, Guid ActorId, DateTimeOffset At, string Reason, string Payload);

public sealed class SupportSettingsStore(SupportDbContext db, TimeProvider clock) : ISupportSettings
{
    public Task LockForWriteAsync(CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"support:settings"}, 0))", ct);

    public async Task<SupportOptions> ReadAsync(CancellationToken ct)
    {
        var payload = await db.Revisions.AsNoTracking().OrderByDescending(x => x.At).ThenByDescending(x => x.Id)
            .Select(x => x.Payload).FirstOrDefaultAsync(ct);
        return payload is null ? SupportOptions.Defaults() : JsonSerializer.Deserialize<SupportOptions>(payload)!.WithUsableRejectReasons().WithCancelRequest();
    }

    public async Task SaveAsync(Guid actor, string reason, SupportOptions settings, CancellationToken ct)
    {
        db.Revisions.Add(new(Ids.New(), actor, clock.GetUtcNow(), reason, JsonSerializer.Serialize(settings)));
        await db.SaveChangesAsync(ct);
    }
}

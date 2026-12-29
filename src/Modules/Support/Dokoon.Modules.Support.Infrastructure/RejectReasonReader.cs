using Dokoon.Modules.Content.Contracts;
using Dokoon.Modules.Support.Application;

namespace Dokoon.Modules.Support.Infrastructure;

/// <summary>The reasons the admin manages in the support settings.</summary>
public sealed class RejectReasonReader(ISupportSettings store) : IRejectReasons
{
    public async Task<IReadOnlyList<RejectReasonInfo>> ListAsync(CancellationToken ct)
        => [.. ((await store.ReadAsync(ct)).RejectReasons ?? [])
            .Select(reason => new RejectReasonInfo(reason.Id, reason.Label, reason.Fault ?? "NONE", reason.AppliesTo))];
}

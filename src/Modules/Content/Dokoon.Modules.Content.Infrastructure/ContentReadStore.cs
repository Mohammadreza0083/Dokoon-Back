using Dokoon.Modules.Content.Application.Abstractions;
using Dokoon.Modules.Content.Domain;
using Dokoon.Modules.Content.Infrastructure.Persistence;

namespace Dokoon.Modules.Content.Infrastructure;

#pragma warning disable CS9113 // red phase: removed with the implementation
public sealed class ContentReadStore(ContentDbContext db) : IContentReadStore
{
    public Task<AppConfigView?> GetAppConfigAsync(CancellationToken ct) => throw new NotImplementedException();
    public Task<PageView?> GetPublishedPageAsync(ContentKey key, CancellationToken ct) => throw new NotImplementedException();
    public Task<SupportInfoView> GetSupportInfoAsync(CancellationToken ct) => throw new NotImplementedException();
    public Task<IReadOnlyList<DocTypeView>> ListDocTypesAsync(PartnerAudience audience, CancellationToken ct) => throw new NotImplementedException();
    public Task<IReadOnlyList<RejectReasonView>> ListRejectReasonsAsync(CancellationToken ct) => throw new NotImplementedException();
}

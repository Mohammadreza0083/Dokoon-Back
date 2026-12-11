// TDD skeleton (E5)
using Dokoon.Modules.Onboarding.Contracts;

namespace Dokoon.Modules.Onboarding.Application;

public sealed record ExpiringCourierDocument(Guid UserId, Guid DocTypeId, DateOnly ExpiresAt, string? LastNotice);

public interface ICourierDocumentExpiryStore
{
    Task<IReadOnlyList<ExpiringCourierDocument>> ApprovedExpiringByAsync(DateOnly through, CancellationToken ct);
    Task RecordNoticeAsync(CourierDocumentExpiring notice, CancellationToken ct);
}

public sealed class CourierDocumentExpiryScanner
{
    public CourierDocumentExpiryScanner(ICourierDocumentExpiryStore store, TimeProvider clock) { }

    public Task ScanOnceAsync(CancellationToken ct) => throw new NotImplementedException();
}

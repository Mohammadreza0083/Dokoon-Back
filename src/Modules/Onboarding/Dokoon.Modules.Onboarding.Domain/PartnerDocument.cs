// TDD skeleton (E5)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Onboarding.Domain;

public enum DocumentOwner { Restaurant, Courier }
public enum PartnerDocumentStatus { Waiting, Approved, Rejected }

public sealed class PartnerDocument : AggregateRoot<Guid>
{
    private PartnerDocument() { }

    public Guid UploadId => throw new NotImplementedException();
    public PartnerDocumentStatus Status => throw new NotImplementedException();
    public DateOnly? ExpiresAt => throw new NotImplementedException();

    public static PartnerDocument Submit(Guid ownerUserId, DocumentOwner kind, Guid docTypeId, Guid uploadId, DateTimeOffset now)
        => throw new NotImplementedException();

    public void Resubmit(Guid uploadId, DateTimeOffset now) => throw new NotImplementedException();
    public void Approve(DateOnly? expiresAt) => throw new NotImplementedException();
}

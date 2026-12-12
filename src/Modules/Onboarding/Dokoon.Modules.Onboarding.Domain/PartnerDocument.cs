using Dokoon.SharedKernel;

namespace Dokoon.Modules.Onboarding.Domain;

public enum DocumentOwner { Restaurant, Courier }
public enum PartnerDocumentStatus { Waiting, Approved, Rejected }

/// <summary>
/// One partner document (B-28/B-29): the upload plus its review state. There is at most one live row
/// per owner, kind and document type; sending a new file returns that row to Waiting (renewal).
/// </summary>
public sealed class PartnerDocument : AggregateRoot<Guid>
{
    public const int RejectReasonMaxLength = 300;

    private PartnerDocument() { }

    public Guid OwnerUserId { get; private set; }
    public DocumentOwner Kind { get; private set; }
    public Guid DocTypeId { get; private set; }
    public Guid UploadId { get; private set; }
    public PartnerDocumentStatus Status { get; private set; }
    public string? RejectReason { get; private set; }

    /// <summary>Courier documents only: the date the document stops being valid (a warning, never a block).</summary>
    public DateOnly? ExpiresAt { get; private set; }

    /// <summary>The expiry stage already announced: "30d", "7d" or "expired".</summary>
    public string? LastExpiryNotice { get; private set; }

    public DateTimeOffset SubmittedAt { get; private set; }

    public static PartnerDocument Submit(Guid ownerUserId, DocumentOwner kind, Guid docTypeId, Guid uploadId, DateTimeOffset now)
    {
        if (ownerUserId == Guid.Empty)
        {
            throw new ArgumentException("A document has an owner.", nameof(ownerUserId));
        }

        if (docTypeId == Guid.Empty)
        {
            throw new ArgumentException("A document has a type.", nameof(docTypeId));
        }

        if (uploadId == Guid.Empty)
        {
            throw new ArgumentException("A document has an upload.", nameof(uploadId));
        }

        return new PartnerDocument
        {
            Id = Ids.New(),
            OwnerUserId = ownerUserId,
            Kind = kind,
            DocTypeId = docTypeId,
            UploadId = uploadId,
            Status = PartnerDocumentStatus.Waiting,
            SubmittedAt = now,
        };
    }

    /// <summary>A new file for an existing row: back to Waiting, the review and the expiry are reset.</summary>
    public void Resubmit(Guid uploadId, DateTimeOffset now)
    {
        if (uploadId == Guid.Empty)
        {
            throw new ArgumentException("A document has an upload.", nameof(uploadId));
        }

        UploadId = uploadId;
        Status = PartnerDocumentStatus.Waiting;
        RejectReason = null;
        ExpiresAt = null;
        LastExpiryNotice = null;
        SubmittedAt = now;
    }

    public void Approve(DateOnly? expiresAt)
    {
        Status = PartnerDocumentStatus.Approved;
        RejectReason = null;
        ExpiresAt = expiresAt;
        LastExpiryNotice = null;
    }

    public Result Reject(string reason)
    {
        if (reason?.Trim() is not { Length: > 0 and <= RejectReasonMaxLength } clean)
        {
            return CommonErrors.Validation(
                new Dictionary<string, string[]> { ["reason"] = [$"The reason is 1..{RejectReasonMaxLength} characters."] });
        }

        Status = PartnerDocumentStatus.Rejected;
        RejectReason = clean;
        return Result.Success();
    }

    /// <summary>Stores the expiry stage and raises the notice; the outbox delivers it after commit.</summary>
    public void RecordExpiryNotice(Contracts.CourierDocumentExpiring notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        LastExpiryNotice = notice.Stage;
        Raise(notice);
    }
}

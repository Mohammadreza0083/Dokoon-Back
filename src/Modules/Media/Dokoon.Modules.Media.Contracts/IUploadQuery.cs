namespace Dokoon.Modules.Media.Contracts;

public sealed record UploadInfo(Guid Id, string StorageKey, string ContentType, long Bytes = 0, bool ForTicket = false);

/// <summary>
/// How other modules (food photos B-26, partner documents B-28) use an upload: only the owner's own
/// upload is ever returned, so an id from the client cannot reach someone else's file (IDOR).
/// </summary>
public interface IUploadQuery
{
    Task<UploadInfo?> GetOwnedAsync(Guid uploadId, Guid ownerId, CancellationToken ct);

    /// <summary>
    /// A signed GET URL (10 minutes) for the owner's own upload, or null for someone else's or an unknown id.
    /// Other modules never sign storage keys themselves.
    /// </summary>
    Task<Uri?> SignedUrlAsync(Guid uploadId, Guid ownerId, CancellationToken ct);
}

namespace Dokoon.Modules.Media.Contracts;

public static class AdminBannerPermissions
{
    public const string Manage = "content.manage";
}

public interface IBannerImagePublisher
{
    /// <summary>Publishes only a banner upload belonging to the caller.</summary>
    Task<PublishedImage?> PublishBannerAsync(Guid uploadId, Guid ownerId, CancellationToken ct);
}

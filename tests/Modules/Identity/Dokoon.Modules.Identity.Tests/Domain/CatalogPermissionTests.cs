using Dokoon.Modules.Identity.Domain.Admins;

namespace Dokoon.Modules.Identity.Tests.Domain;

/// <summary>E4 T6 (B-26): the photo review permission can be granted to an admin.</summary>
public sealed class CatalogPermissionTests
{
    [Fact]
    public void Photo_review_is_a_known_admin_permission()
        => AdminPermissions.All.ShouldContain("catalog.photos.review");
}

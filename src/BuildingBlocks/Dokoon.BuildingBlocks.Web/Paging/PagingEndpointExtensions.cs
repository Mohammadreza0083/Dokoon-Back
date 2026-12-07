using Microsoft.AspNetCore.Builder;

namespace Dokoon.BuildingBlocks.Web.Paging;

/// <summary>Marks a GET route that returns a plain array on purpose (a small, admin-curated list).</summary>
/// <param name="Reason">Why the list cannot grow without bound; required, not empty.</param>
public sealed record PagingExemption(string Reason);

public static class PagingEndpointExtensions
{
    /// <summary>
    /// Project rule: every list that grows with data or per user is cursor-paged (CursorPage). A route
    /// that returns a plain array must say why with this marker; the guard-rail test refuses any other.
    /// </summary>
    public static RouteHandlerBuilder ExemptFromPaging(this RouteHandlerBuilder builder, string reason)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return builder.WithMetadata(new PagingExemption(reason.Trim()));
    }
}

using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Dispatch.Application.Abstractions;
using Microsoft.AspNetCore.Http;

namespace Dokoon.Modules.Dispatch.Endpoints;

/// <summary>The courier of the session; the Application layer never sees HTTP.</summary>
internal sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public Guid UserId => AccessClaims.UserIdOf(
        accessor.HttpContext?.User ?? throw new InvalidOperationException("No HTTP context."));
}

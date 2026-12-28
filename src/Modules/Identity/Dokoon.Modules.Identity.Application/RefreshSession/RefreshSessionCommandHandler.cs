using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.Modules.Identity.Application.SignIn;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Identity.Application.RefreshSession;

public sealed class RefreshSessionCommandHandler(
    ISessionRepository sessions, IUserRepository users, ISessionRevoker revoker, ITokenService tokens, TimeProvider clock, IAdminCityScope? adminScope = null)
    : ICommandHandler<RefreshSessionCommand, Result<SessionTokens>>
{
    private const string ReuseReason = "refresh_reuse";

    public async ValueTask<Result<SessionTokens>> Handle(RefreshSessionCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();

        // Every way a refresh can fail answers the same, so a thief learns nothing about the token.
        var current = await sessions.GetByRefreshHashForUpdateAsync(tokens.Hash(command.RefreshToken), cancellationToken,
            lockAdmin: command.App == ClientApp.Admin);
        if (current is null)
        {
            return CommonErrors.Unauthorized;
        }

        // A token of another app is refused before anything changes: no rotation and no reuse alarm.
        if (command.App is { } app && current.Audience != app.ToAudience())
        {
            return CommonErrors.Unauthorized;
        }

        var user = await users.GetByIdAsync(current.UserId, cancellationToken);
        if (user is null || !user.IsActive || (command.App == ClientApp.Admin &&
            (!SessionPolicy.IsAdminBrowser(current.Audience, current.DeviceId) || adminScope is null ||
                await adminScope.GetAsync(current.UserId, cancellationToken) is null)))
        {
            return CommonErrors.Unauthorized;
        }

        var accessToken = tokens.NewToken();
        var refreshToken = tokens.NewToken();
        var next = current.Rotate(tokens.Hash(accessToken), tokens.Hash(refreshToken), now);
        if (next.IsFailure)
        {
            if (next.Error == SessionErrors.RefreshReused)
            {
                // The token was copied: kill the family. This command rolls back because it fails, so the
                // revocation commits on its own connection. The presented row is locked here and already
                // retired, which is why it is excluded.
                await revoker.RevokeFamilyExceptAsync(current.FamilyId, current.Id, ReuseReason, now, cancellationToken);
            }

            return CommonErrors.Unauthorized;
        }

        sessions.Add(next.Value);
        return new SessionTokens(accessToken, refreshToken, (int)SessionPolicy.AccessLifetime.TotalSeconds, false, user.Id);
    }
}

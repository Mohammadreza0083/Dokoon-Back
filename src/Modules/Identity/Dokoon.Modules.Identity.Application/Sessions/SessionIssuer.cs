using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.Modules.Identity.Domain.Users;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Application.Sessions;

/// <summary>
/// Starts a login for a verified phone: finds or registers the user and issues the first token pair.
/// An application service, not a command: the sign-in command (B-13) calls it inside its own transaction.
/// </summary>
public sealed class SessionIssuer(IUserRepository users, ISessionRepository sessions, ITokenService tokens, TimeProvider clock)
{
    public async Task<Result<SessionTokens>> IssueAsync(PhoneNumber phone, Audience audience, string? deviceId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(phone);
        var now = clock.GetUtcNow();

        var user = await users.GetByPhoneAsync(phone, ct);
        var isNew = user is null;
        if (user is not null && !user.IsActive)
        {
            return CommonErrors.Forbidden;
        }

        if (user is null)
        {
            user = User.Register(phone, now);
            users.Add(user);
        }

        var accessToken = tokens.NewToken();
        var refreshToken = tokens.NewToken();
        sessions.Add(Session.Start(user.Id, audience, tokens.Hash(accessToken), tokens.Hash(refreshToken), deviceId, now));

        return new SessionTokens(accessToken, refreshToken, (int)SessionPolicy.AccessLifetime.TotalSeconds, isNew, user.Id);
    }
}

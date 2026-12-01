using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Identity.Application.RevokeSession;

public sealed class RevokeSessionCommandHandler(ISessionRevoker revoker, TimeProvider clock)
    : ICommandHandler<RevokeSessionCommand, Result>
{
    private const string LogoutReason = "logout";

    public async ValueTask<Result> Handle(RevokeSessionCommand command, CancellationToken cancellationToken)
    {
        // Idempotent: revoking a session that is already gone is still a successful logout.
        await revoker.RevokeSessionAsync(command.SessionId, LogoutReason, clock.GetUtcNow(), cancellationToken);
        return Result.Success();
    }
}

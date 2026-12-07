using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Users;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Identity.Application.Suspension;

public sealed class SuspendUserCommandHandler(IUserRepository users, ISessionRevoker revoker, IMessageInbox inbox, TimeProvider clock)
    : ICommandHandler<SuspendUserCommand, Result>
{
    public async ValueTask<Result> Handle(SuspendUserCommand command, CancellationToken cancellationToken)
    {
        if (command.MessageId is { } id && !await inbox.TryMarkProcessedAsync(id, SuspensionConsumers.Suspend, cancellationToken))
        {
            return Result.Success();
        }

        var user = await users.GetByIdAsync(command.UserId, cancellationToken);
        if (user is null)
        {
            return Result.Success();
        }

        var now = clock.GetUtcNow();
        if (command.Reason == SuspensionReasons.AccountDeleted)
        {
            if (user.Status != UserStatus.Deleted)
            {
                await users.RetirePhoneChallengesAsync(user.Phone, cancellationToken);
                user.Delete(now);
            }
        }
        else
        {
            user.Suspend();
        }

        await revoker.RevokeAllForUserAsync(user.Id, command.Reason, now, cancellationToken);
        return Result.Success();
    }
}

public sealed class ReinstateUserCommandHandler(IUserRepository users, IMessageInbox inbox)
    : ICommandHandler<ReinstateUserCommand, Result>
{
    public async ValueTask<Result> Handle(ReinstateUserCommand command, CancellationToken cancellationToken)
    {
        if (command.MessageId is { } id && !await inbox.TryMarkProcessedAsync(id, SuspensionConsumers.Reinstate, cancellationToken))
        {
            return Result.Success();
        }

        var user = await users.GetByIdAsync(command.UserId, cancellationToken);
        user?.Reinstate();
        return Result.Success();
    }
}

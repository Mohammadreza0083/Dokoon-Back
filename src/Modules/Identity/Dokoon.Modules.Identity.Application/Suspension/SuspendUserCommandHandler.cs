// TDD skeleton (E3): parameters are used by the implementation; remove this pragma with it.
#pragma warning disable CS9113
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Identity.Application.Suspension;

public sealed class SuspendUserCommandHandler(IUserRepository users, ISessionRevoker revoker, IMessageInbox inbox, TimeProvider clock)
    : ICommandHandler<SuspendUserCommand, Result>
{
    public ValueTask<Result> Handle(SuspendUserCommand command, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

public sealed class ReinstateUserCommandHandler(IUserRepository users, IMessageInbox inbox)
    : ICommandHandler<ReinstateUserCommand, Result>
{
    public ValueTask<Result> Handle(ReinstateUserCommand command, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

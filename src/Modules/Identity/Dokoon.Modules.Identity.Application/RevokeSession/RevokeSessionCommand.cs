using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Identity.Application.RevokeSession;

/// <summary>Logout: revokes the session the caller is signed in with.</summary>
public sealed record RevokeSessionCommand(Guid SessionId) : ICommand<Result>;

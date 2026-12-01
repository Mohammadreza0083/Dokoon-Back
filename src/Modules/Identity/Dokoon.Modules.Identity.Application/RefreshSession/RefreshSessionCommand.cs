using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Identity.Application.RefreshSession;

public sealed record RefreshSessionCommand(string RefreshToken) : ICommand<Result<SessionTokens>>;

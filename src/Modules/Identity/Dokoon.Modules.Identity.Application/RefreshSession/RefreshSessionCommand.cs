using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.Modules.Identity.Application.SignIn;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Identity.Application.RefreshSession;

/// <param name="RefreshToken">The plain refresh token the client holds.</param>
/// <param name="App">The app whose refresh route was called; a token of another app is refused. Null skips the check.</param>
public sealed record RefreshSessionCommand(string RefreshToken, ClientApp? App = null) : ICommand<Result<SessionTokens>>;

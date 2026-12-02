using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Identity.Application.SignIn;

/// <summary>Verifies the code and starts a session in one transaction.</summary>
public sealed record SignInWithOtpCommand(string Phone, string Code, string? DeviceId, ClientApp App) : ICommand<Result<SignedIn>>;

/// <param name="Tokens">The new token pair, plain, on its way to the client.</param>
/// <param name="Phone">Canonical 09xxxxxxxxx: the caller just proved it owns this number.</param>
/// <param name="PartnerStatus">Onboarding status for the restaurant and courier apps; null for customers.</param>
public sealed record SignedIn(SessionTokens Tokens, string Phone, string? PartnerStatus);

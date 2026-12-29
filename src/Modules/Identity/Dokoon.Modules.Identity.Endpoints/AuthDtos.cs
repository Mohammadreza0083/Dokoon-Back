using System.Text.Json.Serialization;
using Dokoon.Modules.Identity.Application.RequestOtp;
using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.Modules.Identity.Application.SignIn;

namespace Dokoon.Modules.Identity.Endpoints;

// Request bodies. Every field is optional at the binding level so a missing field reaches the
// validator and answers 422 with field details instead of a bare 400.

/// <summary>Asks for a sign-in code.</summary>
/// <param name="Phone">Mobile number, e.g. 09121234567. Persian or Arabic digits are accepted.</param>
public sealed record OtpRequestBody(string? Phone);

/// <summary>Signs in with the code.</summary>
/// <param name="Phone">The number the code was sent to.</param>
/// <param name="Code">The 4-digit code from the SMS.</param>
/// <param name="DeviceId">Optional stable id of the device.</param>
public sealed record OtpVerifyBody(string? Phone, string? Code, string? DeviceId);

/// <summary>Swaps a refresh token for a new pair.</summary>
/// <param name="RefreshToken">The refresh token of the current pair. It is single use.</param>
public sealed record RefreshBody(string? RefreshToken);

// Responses: exactly the fields of each contract, nothing from the domain.

/// <summary>The code was sent.</summary>
/// <param name="ResendAfterSec">Seconds before another code may be requested.</param>
/// <param name="CodeLength">Number of digits in the code.</param>
public sealed record OtpSentResponse(int ResendAfterSec, int CodeLength)
{
    /// <summary>Maps the command result.</summary>
    public static OtpSentResponse From(OtpRequested sent)
    {
        ArgumentNullException.ThrowIfNull(sent);
        return new(sent.ResendAfterSec, sent.CodeLength);
    }
}

/// <summary>The signed-in person, as far as Identity knows them (profile fields come from E3).</summary>
/// <param name="Id">User id.</param>
/// <param name="Phone">The verified mobile number.</param>
public sealed record AuthUserResponse(string Id, string Phone);

/// <summary>Customer sign-in response when the session is carried in cookies.</summary>
internal sealed record CustomerSiteSignInResponse(int ExpiresInSec, bool IsNewUser, AuthUserResponse User);

/// <summary>Restaurant sign-in response when the session is carried in cookies.</summary>
internal sealed record RestaurantSiteSignInResponse(string? Status);

/// <summary>Customer contract: AuthResult. The user is present after a sign-in, not after a refresh.</summary>
/// <param name="AccessToken">Opaque bearer token, valid 15 minutes.</param>
/// <param name="RefreshToken">Opaque single-use refresh token.</param>
/// <param name="ExpiresInSec">Lifetime of the access token in seconds.</param>
/// <param name="IsNewUser">True on the first sign-in of this number.</param>
/// <param name="User">The signed-in user; omitted after a refresh.</param>
public sealed record AuthResultResponse(
    string AccessToken,
    string RefreshToken,
    int ExpiresInSec,
    bool IsNewUser,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AuthUserResponse? User)
{
    /// <summary>Maps a sign-in.</summary>
    public static AuthResultResponse From(SignedIn signedIn)
    {
        ArgumentNullException.ThrowIfNull(signedIn);
        var t = signedIn.Tokens;
        return new(t.AccessToken, t.RefreshToken, t.ExpiresInSec, t.IsNewUser, new AuthUserResponse(t.UserId.ToString(), signedIn.Phone));
    }

    /// <summary>Maps a refresh.</summary>
    public static AuthResultResponse From(SessionTokens tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        return new(tokens.AccessToken, tokens.RefreshToken, tokens.ExpiresInSec, tokens.IsNewUser, null);
    }
}

/// <summary>Restaurant contract: RestaurantAuth. The status is present after a sign-in, not after a refresh.</summary>
/// <param name="AccessToken">Opaque bearer token, valid 15 minutes.</param>
/// <param name="RefreshToken">Opaque single-use refresh token.</param>
/// <param name="Status">Onboarding status: pending, needs_docs, rejected or active.</param>
public sealed record RestaurantAuthResponse(
    string AccessToken,
    string RefreshToken,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Status)
{
    /// <summary>Maps a sign-in.</summary>
    public static RestaurantAuthResponse From(SignedIn signedIn)
    {
        ArgumentNullException.ThrowIfNull(signedIn);
        return new(signedIn.Tokens.AccessToken, signedIn.Tokens.RefreshToken, signedIn.PartnerStatus);
    }

    /// <summary>Maps a refresh.</summary>
    public static RestaurantAuthResponse From(SessionTokens tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        return new(tokens.AccessToken, tokens.RefreshToken, null);
    }
}

/// <summary>One required courier document and its review state.</summary>
/// <param name="Type">Document type id.</param>
/// <param name="Status">ok, wait or bad.</param>
public sealed record CourierDocResponse(string Type, string Status);

/// <summary>Courier contract: Me. Browsers get the tokens in HttpOnly cookies only; the Android app gets them in the body.</summary>
/// <param name="Phone">The verified mobile number.</param>
/// <param name="Status">Onboarding status: pending, approved or suspended.</param>
/// <param name="Docs">Documents and their state; empty until onboarding (B-29).</param>
/// <param name="AccessToken">Android app only: opaque bearer token, valid 15 minutes.</param>
/// <param name="RefreshToken">Android app only: opaque single-use refresh token.</param>
/// <param name="ExpiresInSec">Android app only: lifetime of the access token in seconds.</param>
public sealed record CourierMeResponse(string Phone, string Status, IReadOnlyList<CourierDocResponse> Docs,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AccessToken = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RefreshToken = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ExpiresInSec = null)
{
    /// <summary>Maps a sign-in of the Android app.</summary>
    public static CourierMeResponse WithTokens(SignedIn signedIn)
        => From(signedIn) with
        {
            AccessToken = signedIn.Tokens.AccessToken,
            RefreshToken = signedIn.Tokens.RefreshToken,
            ExpiresInSec = signedIn.Tokens.ExpiresInSec,
        };

    /// <summary>Maps a sign-in.</summary>
    public static CourierMeResponse From(SignedIn signedIn)
    {
        ArgumentNullException.ThrowIfNull(signedIn);
        return new(signedIn.Phone, signedIn.PartnerStatus ?? string.Empty, []);
    }
}

/// <summary>The rotated pair of the courier Android app.</summary>
/// <param name="AccessToken">Opaque bearer token, valid 15 minutes.</param>
/// <param name="RefreshToken">Opaque single-use refresh token.</param>
/// <param name="ExpiresInSec">Lifetime of the access token in seconds.</param>
public sealed record CourierRefreshResponse(string AccessToken, string RefreshToken, int ExpiresInSec);

/// <summary>Fleet draft contract: the fleet the manager belongs to.</summary>
/// <param name="Id">Fleet id.</param>
/// <param name="Name">Display name.</param>
/// <param name="Type">taxi or motor_team.</param>
/// <param name="Status">active or suspended.</param>
public sealed record FleetSummaryResponse(Guid Id, string Name, string Type, string Status)
{
    /// <summary>Maps the contract view.</summary>
    public static FleetSummaryResponse From(Dokoon.Modules.Onboarding.Contracts.FleetSummary fleet)
    {
        ArgumentNullException.ThrowIfNull(fleet);
        return new(fleet.Id, fleet.Name, fleet.Type, fleet.Status);
    }
}

/// <summary>Fleet sign-in over the web cookie: the session never appears in the body.</summary>
public sealed record FleetSignInResponse(FleetSummaryResponse Fleet);

/// <summary>Fleet sign-in for the app: bearer tokens plus the fleet.</summary>
public sealed record FleetBearerSignInResponse(string AccessToken, string RefreshToken, FleetSummaryResponse Fleet);

/// <summary>Fleet refresh for bearer clients.</summary>
public sealed record FleetRefreshResponse(string AccessToken, string RefreshToken);

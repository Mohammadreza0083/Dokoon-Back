using System.Security.Cryptography;
using System.Text;
using Dokoon.Modules.Identity.Application.Abstractions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Identity.Infrastructure.Sessions;

public sealed class TokenService(IOptions<IdentityOptions> options) : ITokenService
{
    private const int TokenBytes = 32;
    private readonly Lazy<byte[]> _key = new(() => IdentityOptions.DecodeTokenHashKey(options.Value.TokenHashKey)
        ?? throw new InvalidOperationException("Identity:TokenHashKey is missing, malformed or shorter than 32 bytes."));

    public string NewToken() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(TokenBytes));

    public string Hash(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return WebEncoders.Base64UrlEncode(HMACSHA256.HashData(_key.Value, Encoding.UTF8.GetBytes(token)));
    }
}

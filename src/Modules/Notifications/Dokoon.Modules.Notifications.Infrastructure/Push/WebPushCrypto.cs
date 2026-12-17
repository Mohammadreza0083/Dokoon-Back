// TDD skeleton (E9)
using System.Security.Cryptography;

namespace Dokoon.Modules.Notifications.Infrastructure.Push;

public static class WebPushCrypto
{
    public static byte[] Encrypt(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> uaPublicKey, ReadOnlySpan<byte> authSecret,
        ECDiffieHellman asKeys, ReadOnlySpan<byte> salt) => throw new NotImplementedException();
}

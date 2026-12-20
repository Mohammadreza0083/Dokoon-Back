using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Dokoon.Modules.Notifications.Infrastructure.Push;

public static class WebPushCrypto
{
    private const int RecordSize = 4096;
    private const int HeaderSize = 86;
    private const int TagSize = 16;

    public static byte[] Encrypt(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> uaPublicKey, ReadOnlySpan<byte> authSecret,
        ECDiffieHellman asKeys, ReadOnlySpan<byte> salt)
    {
        ArgumentNullException.ThrowIfNull(asKeys);
        ArgumentOutOfRangeException.ThrowIfNotEqual(authSecret.Length, 16);
        ArgumentOutOfRangeException.ThrowIfNotEqual(salt.Length, 16);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(plaintext.Length, RecordSize - HeaderSize - TagSize - 1);
        using var userAgent = ECDiffieHellman.Create(PushKeyEncoding.DecodePublic(uaPublicKey));
        using var userPublic = userAgent.PublicKey;
        var senderPublic = PushKeyEncoding.EncodePublic(asKeys.ExportParameters(false).Q);
        var shared = asKeys.DeriveRawSecretAgreement(userPublic);
        Span<byte> info = stackalloc byte[144];
        "WebPush: info\0"u8.CopyTo(info);
        uaPublicKey.CopyTo(info[14..]);
        senderPublic.CopyTo(info[79..]);
        Span<byte> inputKey = stackalloc byte[32];
        Span<byte> contentKey = stackalloc byte[16];
        Span<byte> nonce = stackalloc byte[12];
        try
        {
            HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, inputKey, authSecret, info);
            HKDF.DeriveKey(HashAlgorithmName.SHA256, inputKey, contentKey, salt, "Content-Encoding: aes128gcm\0"u8);
            HKDF.DeriveKey(HashAlgorithmName.SHA256, inputKey, nonce, salt, "Content-Encoding: nonce\0"u8);
            var encrypted = new byte[HeaderSize + plaintext.Length + 1 + TagSize];
            salt.CopyTo(encrypted);
            BinaryPrimitives.WriteUInt32BigEndian(encrypted.AsSpan(16, 4), RecordSize);
            encrypted[20] = (byte)senderPublic.Length;
            senderPublic.CopyTo(encrypted.AsSpan(21));
            Span<byte> record = stackalloc byte[plaintext.Length + 1];
            plaintext.CopyTo(record);
            record[^1] = 2;
            using var cipher = new AesGcm(contentKey, TagSize);
            cipher.Encrypt(nonce, record, encrypted.AsSpan(HeaderSize, record.Length), encrypted.AsSpan(^TagSize));
            return encrypted;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(shared);
            CryptographicOperations.ZeroMemory(inputKey);
            CryptographicOperations.ZeroMemory(contentKey);
            CryptographicOperations.ZeroMemory(nonce);
        }
    }
}

internal static class PushKeyEncoding
{
    internal static ECParameters DecodePublic(ReadOnlySpan<byte> raw)
    {
        if (raw.Length != 65 || raw[0] != 4)
        {
            throw new CryptographicException("Invalid uncompressed P-256 key.");
        }

        return new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = raw[1..33].ToArray(), Y = raw[33..].ToArray() },
        };
    }

    internal static byte[] EncodePublic(ECPoint point) => [4, .. point.X!, .. point.Y!];
}

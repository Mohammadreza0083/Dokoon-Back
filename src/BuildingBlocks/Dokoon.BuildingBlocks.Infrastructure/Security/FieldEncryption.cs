using System.Buffers.Text;
using System.Collections;
using System.Security.Cryptography;
using System.Text;
using Dokoon.SharedKernel;

namespace Dokoon.BuildingBlocks.Infrastructure.Security;

/// <summary>Versioned authenticated encryption for sensitive financial fields. This is not a password hash.</summary>
public sealed class FieldEncryption
{
    public const string ShebaAad = "dokoon:sheba:v1";
    public const string NationalIdAad = "dokoon:national-id:v1";
    public const string Prefix = "v1.";
    public const int ColumnLength = 128;
    private const string ActiveKeyVariable = "Onboarding__FieldEncryption__ActiveKeyId";
    private const string LegacyVariable = "Onboarding__FieldEncryption__AllowLegacyPlaintext";
    private const string KeysPrefix = "Onboarding__FieldEncryption__Keys__";
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int KeySize = 32;
    private const string InvalidConfiguration = "Field encryption environment keys are missing or invalid.";
    private const string InvalidCiphertext = "Field ciphertext could not be authenticated.";

    private static readonly Lazy<FieldEncryption> EnvironmentCrypto = new(FromEnvironment);
    private readonly string activeKeyId;
    private readonly bool allowLegacyPlaintext;
    private readonly Dictionary<string, byte[]> keys = new(StringComparer.Ordinal);

    public FieldEncryption(string activeKeyId, IReadOnlyDictionary<string, string> encodedKeys, bool allowLegacyPlaintext = false)
    {
        ArgumentNullException.ThrowIfNull(encodedKeys);
        if (!ValidId(activeKeyId) || !encodedKeys.ContainsKey(activeKeyId))
        {
            throw new InvalidOperationException(InvalidConfiguration);
        }

        this.activeKeyId = activeKeyId;
        this.allowLegacyPlaintext = allowLegacyPlaintext;
        foreach (var (id, encoded) in encodedKeys)
        {
            var key = new byte[KeySize];
            if (!ValidId(id) || !Convert.TryFromBase64String(encoded, key, out var written) || written != KeySize)
            {
                CryptographicOperations.ZeroMemory(key);
                throw new InvalidOperationException(InvalidConfiguration);
            }

            keys.Add(id, key);
        }
    }

    /// <summary>Reads only environment variables; the ring remains fixed until the process restarts.</summary>
    public static FieldEncryption Current => EnvironmentCrypto.Value;

    public static FieldEncryption FromEnvironment()
    {
        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string name && name.StartsWith(KeysPrefix, StringComparison.Ordinal) && entry.Value is string value)
            {
                keys.Add(name[KeysPrefix.Length..], value);
            }
        }

        var legacyValue = Environment.GetEnvironmentVariable(LegacyVariable);
        if (legacyValue is not null && !bool.TryParse(legacyValue, out _))
        {
            throw new InvalidOperationException(InvalidConfiguration);
        }

        return new FieldEncryption(Environment.GetEnvironmentVariable(ActiveKeyVariable) ?? string.Empty, keys,
            bool.TryParse(legacyValue, out var allowLegacy) && allowLegacy);
    }

    public static bool IsEnvironmentValid()
    {
        try
        {
            _ = Current;
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    public string Encrypt(string plaintext, string aad)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        ArgumentNullException.ThrowIfNull(aad);
        var clear = Encoding.UTF8.GetBytes(plaintext);
        var envelope = new byte[NonceSize + clear.Length + TagSize];
        try
        {
            var nonce = envelope.AsSpan(0, NonceSize);
            RandomNumberGenerator.Fill(nonce);
            using var aes = new AesGcm(keys[activeKeyId], TagSize);
            aes.Encrypt(nonce, clear, envelope.AsSpan(NonceSize, clear.Length), envelope.AsSpan(NonceSize + clear.Length), Encoding.UTF8.GetBytes(aad));
            return Prefix + activeKeyId + "." + Base64Url.EncodeToString(envelope);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clear);
        }
    }

    public string Decrypt(string ciphertext, string aad)
    {
        ArgumentNullException.ThrowIfNull(ciphertext);
        ArgumentNullException.ThrowIfNull(aad);
        var parts = ciphertext.Split('.');
        if (parts.Length != 3 || parts[0] != "v1" || !keys.TryGetValue(parts[1], out var key))
        {
            throw new CryptographicException(InvalidCiphertext);
        }

        byte[] envelope;
        try
        {
            envelope = Base64Url.DecodeFromChars(parts[2]);
        }
        catch (FormatException)
        {
            throw new CryptographicException(InvalidCiphertext);
        }

        if (envelope.Length < NonceSize + TagSize || !string.Equals(Base64Url.EncodeToString(envelope), parts[2], StringComparison.Ordinal))
        {
            throw new CryptographicException(InvalidCiphertext);
        }

        var clear = new byte[envelope.Length - NonceSize - TagSize];
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(envelope.AsSpan(0, NonceSize), envelope.AsSpan(NonceSize, clear.Length),
                envelope.AsSpan(NonceSize + clear.Length), clear, Encoding.UTF8.GetBytes(aad));
            return Encoding.UTF8.GetString(clear);
        }
        catch (CryptographicException)
        {
            throw new CryptographicException(InvalidCiphertext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clear);
        }
    }

    /// <summary>Converts only valid, canonical legacy field values during the operator-run backfill.</summary>
    public string EncryptLegacy(string stored, string aad)
        => IsCanonicalLegacy(stored, aad) ? Encrypt(stored, aad) : throw new CryptographicException(InvalidCiphertext);

    /// <summary>Temporary compatibility with legacy cleartext, never a fallback for invalid ciphertext.</summary>
    public string DecryptStored(string stored, string aad)
    {
        ArgumentNullException.ThrowIfNull(stored);
        if (stored.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return Decrypt(stored, aad);
        }

        if (allowLegacyPlaintext && IsCanonicalLegacy(stored, aad))
        {
            return stored;
        }

        throw new CryptographicException(InvalidCiphertext);
    }

    private static bool IsCanonicalLegacy(string stored, string aad)
        => aad switch
        {
            ShebaAad => Sheba.Create(stored) is { IsSuccess: true } sheba && sheba.Value.Value == stored,
            NationalIdAad => NationalId.Create(stored) is { IsSuccess: true } nationalId && nationalId.Value.Value == stored,
            _ => false,
        };

    private static bool ValidId(string id)
        => id.Length is >= 1 and <= 32 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}

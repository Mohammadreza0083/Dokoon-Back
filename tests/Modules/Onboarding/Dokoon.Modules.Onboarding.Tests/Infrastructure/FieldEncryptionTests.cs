using System.Security.Cryptography;
using Dokoon.BuildingBlocks.Infrastructure.Security;

namespace Dokoon.Modules.Onboarding.Tests.Infrastructure;

public sealed class FieldEncryptionTests
{
    private const string Synthetic = "synthetic-value";

    [Fact]
    public void Encrypts_with_random_nonces_and_authenticates_the_field_type()
    {
        var crypto = Create("first");
        var first = crypto.Encrypt(Synthetic, FieldEncryption.ShebaAad);
        var second = crypto.Encrypt(Synthetic, FieldEncryption.ShebaAad);
        first.StartsWith("v1.first.", StringComparison.Ordinal).ShouldBeTrue();
        (first != second).ShouldBeTrue();
        (crypto.Decrypt(first, FieldEncryption.ShebaAad) == Synthetic).ShouldBeTrue();
        Should.Throw<CryptographicException>(() => crypto.Decrypt(first, FieldEncryption.NationalIdAad));
        Should.Throw<CryptographicException>(() => Create("first").Decrypt(first, FieldEncryption.ShebaAad));
        var index = first.LastIndexOf('.') + 1;
        var tampered = first[..index] + (first[index] == 'A' ? "B" : "A") + first[(index + 1)..];
        var error = Should.Throw<CryptographicException>(() => crypto.Decrypt(tampered, FieldEncryption.ShebaAad));
        error.Message.ShouldNotContain(Synthetic);
    }

    [Fact]
    public void Rotation_reads_old_ciphertext_and_writes_only_with_the_new_key()
    {
        var firstKey = RandomKey();
        var old = new FieldEncryption("first", new Dictionary<string, string> { ["first"] = firstKey });
        var rotated = new FieldEncryption("second", new Dictionary<string, string>
        {
            ["first"] = firstKey,
            ["second"] = RandomKey(),
        });
        var encrypted = old.Encrypt(Synthetic, FieldEncryption.ShebaAad);
        (rotated.Decrypt(encrypted, FieldEncryption.ShebaAad) == Synthetic).ShouldBeTrue();
        rotated.Encrypt(Synthetic, FieldEncryption.ShebaAad).StartsWith("v1.second.", StringComparison.Ordinal).ShouldBeTrue();
        Should.Throw<CryptographicException>(() => rotated.DecryptStored(Synthetic, FieldEncryption.ShebaAad));
        var legacy = new FieldEncryption("first", new Dictionary<string, string> { ["first"] = firstKey }, allowLegacyPlaintext: true);
        const string legacyAccount = "IR890000000000000012344567";
        (legacy.DecryptStored(legacyAccount, FieldEncryption.ShebaAad) == legacyAccount).ShouldBeTrue();
        Should.Throw<CryptographicException>(() => legacy.DecryptStored(Synthetic, FieldEncryption.ShebaAad));
        Should.Throw<CryptographicException>(() => legacy.DecryptStored(encrypted[3..], FieldEncryption.ShebaAad));
        Should.Throw<CryptographicException>(() => rotated.DecryptStored(legacyAccount, FieldEncryption.ShebaAad));
        (rotated.Decrypt(rotated.EncryptLegacy(legacyAccount, FieldEncryption.ShebaAad), FieldEncryption.ShebaAad) == legacyAccount).ShouldBeTrue();
        Should.Throw<CryptographicException>(() => rotated.EncryptLegacy(encrypted[3..], FieldEncryption.ShebaAad));
        Should.Throw<CryptographicException>(() => legacy.DecryptStored("v1.invalid", FieldEncryption.ShebaAad));
        Should.Throw<CryptographicException>(() => rotated.DecryptStored("v1.invalid", FieldEncryption.ShebaAad));
    }

    [Fact]
    public void Rejects_missing_unknown_and_invalid_keys_without_echoing_values()
    {
        Should.Throw<InvalidOperationException>(() => new FieldEncryption("missing", new Dictionary<string, string>()));
        Should.Throw<InvalidOperationException>(() => new FieldEncryption("first", new Dictionary<string, string> { ["first"] = "" }));
        Should.Throw<InvalidOperationException>(() => new FieldEncryption("first", new Dictionary<string, string> { ["first"] = RandomKey(), ["old"] = "invalid" }));
    }

    private static FieldEncryption Create(string id) => new(id, new Dictionary<string, string> { [id] = RandomKey() });
    private static string RandomKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
}

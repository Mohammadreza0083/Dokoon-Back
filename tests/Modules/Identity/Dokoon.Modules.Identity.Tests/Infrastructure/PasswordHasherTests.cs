using Dokoon.Modules.Identity.Infrastructure.Admins;

namespace Dokoon.Modules.Identity.Tests.Infrastructure;

/// <summary>E3 T4: admin passwords are stored only as a versioned PBKDF2 hash.</summary>
public sealed class PasswordHasherTests
{
    private static readonly Pbkdf2PasswordHasher Hasher = new();
    private static readonly string Secret = "pw-" + Guid.NewGuid().ToString("N"); // built at run time

    [Fact]
    public void Password_is_stored_only_as_a_versioned_hash()
    {
        var hash = Hasher.Hash(Secret);

        hash.ShouldNotContain(Secret);
        var parts = hash.Split('$');
        parts.Length.ShouldBe(4);
        parts[0].ShouldBe(Pbkdf2PasswordHasher.Version);
        parts[1].ShouldBe("600000");
        Convert.FromBase64String(parts[2]).Length.ShouldBe(16);
        Convert.FromBase64String(parts[3]).Length.ShouldBe(32);
    }

    [Fact]
    public void The_same_password_gets_a_new_salt_each_time()
        => Hasher.Hash(Secret).ShouldNotBe(Hasher.Hash(Secret));

    [Fact]
    public void Verify_accepts_the_password_and_nothing_else()
    {
        var hash = Hasher.Hash(Secret);

        Hasher.Verify(Secret, hash).ShouldBeTrue();
        Hasher.Verify(Secret + "x", hash).ShouldBeFalse();
        Hasher.Verify(string.Empty, hash).ShouldBeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("v1$abc")]
    [InlineData("v9$600000$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("v1$notanumber$AAAA$AAAA")]
    [InlineData("v1$600000$***$***")]
    public void A_malformed_hash_verifies_false_and_never_throws(string stored)
        => Hasher.Verify(Secret, stored).ShouldBeFalse();
}

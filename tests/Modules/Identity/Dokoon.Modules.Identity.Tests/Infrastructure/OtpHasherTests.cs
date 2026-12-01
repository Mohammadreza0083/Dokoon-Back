using Dokoon.Modules.Identity.Infrastructure.Otp;

namespace Dokoon.Modules.Identity.Tests.Infrastructure;

public sealed class OtpHasherTests
{
    private readonly OtpHasher _hasher = new();

    [Fact]
    public void The_hash_never_contains_the_plain_code()
        => _hasher.Hash("4821").ShouldNotContain("4821");

    [Fact]
    public void The_same_code_hashes_differently_each_time_because_of_the_salt()
        => _hasher.Hash("4821").ShouldNotBe(_hasher.Hash("4821"));

    [Fact]
    public void Verify_accepts_the_right_code_and_rejects_a_wrong_one()
    {
        var hash = _hasher.Hash("4821");
        _hasher.Verify("4821", hash).ShouldBeTrue();
        _hasher.Verify("4822", hash).ShouldBeFalse();
        _hasher.Verify("", hash).ShouldBeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-hash")]
    [InlineData("v1$$")]
    public void Verify_returns_false_for_a_malformed_hash_instead_of_throwing(string hash)
        => _hasher.Verify("4821", hash).ShouldBeFalse();
}

using Dokoon.Modules.Identity.Infrastructure;
using Dokoon.Modules.Identity.Infrastructure.Sessions;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Identity.Tests.Infrastructure;

public sealed class TokenServiceTests
{
    private static readonly string KeyA = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());
    private static readonly string KeyB = Convert.ToBase64String(Enumerable.Range(101, 32).Select(i => (byte)i).ToArray());

    private static TokenService Service(string? key = "default")
        => new(Options.Create(new IdentityOptions { TokenHashKey = key == "default" ? KeyA : key }));

    [Fact]
    public void New_tokens_are_unique_url_safe_and_43_characters_long()
    {
        var service = Service();
        var tokens = Enumerable.Range(0, 200).Select(_ => service.NewToken()).ToArray();

        tokens.Distinct().Count().ShouldBe(200);
        foreach (var token in tokens)
        {
            token.Length.ShouldBe(43);
            token.ShouldMatch("^[A-Za-z0-9_-]{43}$");
        }
    }

    [Fact]
    public void The_hash_is_deterministic_and_never_contains_the_token()
    {
        var service = Service();
        var token = service.NewToken();

        service.Hash(token).ShouldBe(service.Hash(token));
        service.Hash(token).ShouldNotContain(token);
        service.Hash(token).Length.ShouldBe(43);
    }

    [Fact]
    public void Different_tokens_hash_differently()
        => Service().Hash("token-one").ShouldNotBe(Service().Hash("token-two"));

    [Fact]
    public void The_hash_depends_on_the_server_key_so_a_database_leak_alone_proves_nothing()
        => Service(KeyA).Hash("same-token").ShouldNotBe(Service(KeyB).Hash("same-token"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not base64 !!")]
    [InlineData("c2hvcnQ=")]
    public void A_missing_malformed_or_short_key_is_refused(string? key)
        => Should.Throw<InvalidOperationException>(() => Service(key).Hash("t"));
}

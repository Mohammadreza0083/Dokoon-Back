using Dokoon.Modules.Customers.Application.Abstractions;
using Dokoon.Modules.Customers.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dokoon.Modules.Customers.Tests.Infrastructure;

/// <summary>E3 T2: referral codes, push-token protection, invite text and registration.</summary>
public sealed class CustomersInfrastructureTests
{
    private static readonly string HashKey = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)(i * 3)).ToArray()); // synthetic, built at run time

    [Fact]
    public void Referral_codes_use_the_unambiguous_alphabet_and_the_fixed_length()
    {
        var generator = new ReferralCodeGenerator();

        for (var i = 0; i < 500; i++)
        {
            var code = generator.Next();
            code.Length.ShouldBe(ReferralCodeGenerator.Length);
            code.All(c => ReferralCodeGenerator.Alphabet.Contains(c)).ShouldBeTrue(code);
        }
    }

    [Fact]
    public void Referral_codes_do_not_repeat_in_practice()
    {
        var generator = new ReferralCodeGenerator();

        Enumerable.Range(0, 20_000).Select(_ => generator.Next()).Distinct().Count().ShouldBe(20_000);
    }

    private static PushTokenProtector Protector(string? key = null)
        => new(new EphemeralDataProtectionProvider(), new CustomersOptions { PushTokenHashKey = key ?? HashKey });

    [Fact]
    public void A_token_hash_is_stable_keyed_and_never_the_token()
    {
        var protector = Protector();

        protector.Hash("push-token-1").ShouldBe(protector.Hash("push-token-1"));
        protector.Hash("push-token-1").ShouldNotBe(protector.Hash("push-token-2"));
        protector.Hash("push-token-1").ShouldNotContain("push-token-1");
        var otherKey = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)(i * 5)).ToArray());
        Protector(otherKey).Hash("push-token-1").ShouldNotBe(protector.Hash("push-token-1"));
    }

    [Fact]
    public void A_protected_token_round_trips_and_does_not_contain_the_token()
    {
        var protector = Protector();

        var cipher = protector.Protect("push-token-1");

        cipher.ShouldNotContain("push-token-1");
        protector.Unprotect(cipher).ShouldBe("push-token-1");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("c2hvcnQ=")]
    public void A_missing_or_short_hash_key_fails_closed(string? key)
        => Should.Throw<InvalidOperationException>(() => new PushTokenProtector(new EphemeralDataProtectionProvider(), new CustomersOptions { PushTokenHashKey = key }).Hash("t"));

    [Fact]
    public void The_invite_template_fills_in_the_code_and_the_link()
    {
        var template = new OptionsInviteTemplate(new CustomersOptions
        {
            InviteLinkTemplate = "https://example.test/i/{code}",
            InviteTextTemplate = "Use {code} at {link}",
        });

        template.LinkFor("K7M2Q9XA").ShouldBe("https://example.test/i/K7M2Q9XA");
        template.TextFor("K7M2Q9XA").ShouldBe("Use K7M2Q9XA at https://example.test/i/K7M2Q9XA");
    }

    [Fact]
    public void The_default_invite_link_points_at_the_site()
        => new OptionsInviteTemplate(new CustomersOptions()).LinkFor("K7M2Q9XA").ShouldBe("https://loghmechiapp.ir/i/K7M2Q9XA");

    [Fact]
    public void The_anonymizer_and_the_outbox_dispatcher_run_in_the_background()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:ConnectionString"] = "Host=localhost;Database=dokoon_test;Username=test;Password=test",
            ["Customers:PushTokenHashKey"] = HashKey,
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddDataProtection();
        services.AddCustomersInfrastructure(configuration);
        using var sp = services.BuildServiceProvider();

        var hosted = sp.GetServices<IHostedService>().Select(h => h.GetType().Name).ToList();
        hosted.ShouldContain(nameof(AccountAnonymizer));
        hosted.ShouldContain(n => n.StartsWith("OutboxDispatcher", StringComparison.Ordinal));
        sp.GetRequiredService<ICustomerActivity>().ShouldBeOfType<NoCustomerActivity>();
    }
}

using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Infrastructure;
using Dokoon.Modules.Identity.Infrastructure.Otp;
using Dokoon.Modules.Identity.Infrastructure.Sessions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Identity.Tests.Infrastructure;

[Collection("Identity infrastructure registration")]
public sealed class IdentityRegistrationTests
{
    private static readonly string ValidKey = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray()); // synthetic, built at run time

    private static ServiceProvider Build(string environment, string? fixedCode, string smsProvider = "Fake", string? tokenKey = "default")
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:ConnectionString"] = "Host=localhost;Database=dokoon_test;Username=test;Password=test",
            ["Identity:FixedOtpCode"] = fixedCode,
            ["Redis:ConnectionString"] = "localhost:6379,abortConnect=false",
            ["Identity:SmsProvider"] = smsProvider,
            ["Identity:TokenHashKey"] = tokenKey == "default" ? ValidKey : tokenKey,
        }).Build();
        var env = Substitute.For<IHostEnvironment>();
        env.EnvironmentName.Returns(environment);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Substitute.For<Mediator.ISender>());
        services.AddSingleton(TimeProvider.System);
        services.AddIdentityInfrastructure(configuration, env);
        return services.BuildServiceProvider();
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Staging")]
    public void A_fixed_code_is_used_outside_production(string environment)
    {
        using var sp = Build(environment, "1234");
        using var scope = sp.CreateScope();
        scope.ServiceProvider.GetRequiredService<IOtpCodeGenerator>().ShouldBeOfType<FixedOtpCodeGenerator>();
    }

    [Fact]
    public void Without_a_fixed_code_codes_are_random()
    {
        using var sp = Build("Development", null);
        using var scope = sp.CreateScope();
        scope.ServiceProvider.GetRequiredService<IOtpCodeGenerator>().ShouldBeOfType<RandomOtpCodeGenerator>();
    }

    [Fact]
    public void A_fixed_code_in_production_fails_closed()
    {
        using var sp = Build("Production", "1234", smsProvider: "Real");
        Should.Throw<OptionsValidationException>(() => sp.GetRequiredService<IOptions<IdentityOptions>>().Value);
    }

    [Fact]
    public void The_fake_sms_sender_in_production_fails_closed()
    {
        using var sp = Build("Production", null, smsProvider: "Fake");
        Should.Throw<OptionsValidationException>(() => sp.GetRequiredService<IOptions<IdentityOptions>>().Value);
    }

    [Theory]
    [InlineData("Development", null)]
    [InlineData("Production", "")]
    [InlineData("Staging", "c2hvcnQ=")]
    [InlineData("Development", "not base64 !!")]
    public void The_token_hash_key_is_required_in_every_environment_and_must_be_strong(string environment, string? key)
    {
        using var sp = Build(environment, null, tokenKey: key);
        var error = Should.Throw<OptionsValidationException>(() => sp.GetRequiredService<IOptions<IdentityOptions>>().Value);
        error.Message.ShouldContain("Identity:TokenHashKey");
        if (!string.IsNullOrEmpty(key)) error.Message.ShouldNotContain(key);
    }

    [Fact]
    public async Task Session_services_are_registered()
    {
        await using var sp = Build("Development", null);
        using var scope = sp.CreateScope();
        scope.ServiceProvider.GetRequiredService<Dokoon.BuildingBlocks.Application.Security.IAccessTokenValidator>().ShouldBeOfType<OpaqueSessionValidator>();
        scope.ServiceProvider.GetRequiredService<ITokenService>().ShouldBeOfType<TokenService>();
        scope.ServiceProvider.GetRequiredService<ISessionRevoker>().ShouldBeOfType<SessionRevoker>();
        scope.ServiceProvider.GetRequiredService<ISessionRepository>().ShouldBeOfType<SessionRepository>();
        scope.ServiceProvider.GetRequiredService<IUserRepository>().ShouldBeOfType<UserRepository>();
        scope.ServiceProvider.GetRequiredService<Dokoon.Modules.Identity.Application.Sessions.SessionIssuer>().ShouldNotBeNull();
    }

    [Fact]
    public void A_unit_of_work_is_registered_for_the_module()
    {
        using var sp = Build("Development", null);
        using var scope = sp.CreateScope();
        scope.ServiceProvider.GetKeyedService<Dokoon.BuildingBlocks.Application.IUnitOfWork>("Identity").ShouldNotBeNull();
    }

    [Fact]
    public void Suspension_events_have_consumers_and_the_inbox_is_registered()
    {
        using var sp = Build("Development", null);
        using var scope = sp.CreateScope();

        scope.ServiceProvider.GetServices<IIntegrationEventConsumer<SubjectSuspended>>().ShouldHaveSingleItem().ShouldBeOfType<SubjectSuspendedConsumer>();
        scope.ServiceProvider.GetServices<IIntegrationEventConsumer<SubjectReinstated>>().ShouldHaveSingleItem().ShouldBeOfType<SubjectReinstatedConsumer>();
        scope.ServiceProvider.GetRequiredService<IMessageInbox>().ShouldBeOfType<IdentityMessageInbox>();
    }

    [Fact]
    public void Admin_services_are_registered_and_the_bootstrapper_runs_at_start()
    {
        using var sp = Build("Development", null);
        using var scope = sp.CreateScope();

        scope.ServiceProvider.GetRequiredService<Dokoon.BuildingBlocks.Application.Security.IPermissionChecker>()
            .ShouldBeOfType<Dokoon.Modules.Identity.Infrastructure.Admins.AdminPermissionChecker>();
        scope.ServiceProvider.GetRequiredService<Dokoon.Modules.Identity.Application.Admins.IPasswordHasher>()
            .ShouldBeOfType<Dokoon.Modules.Identity.Infrastructure.Admins.Pbkdf2PasswordHasher>();
        sp.GetServices<IHostedService>().OfType<Dokoon.Modules.Identity.Infrastructure.Admins.AdminBootstrapper>().Count().ShouldBe(1);
    }
}

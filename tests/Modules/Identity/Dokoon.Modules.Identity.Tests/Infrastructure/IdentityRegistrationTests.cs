using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Infrastructure;
using Dokoon.Modules.Identity.Infrastructure.Otp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Identity.Tests.Infrastructure;

public sealed class IdentityRegistrationTests
{
    private static ServiceProvider Build(string environment, string? fixedCode, string smsProvider = "Fake")
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:ConnectionString"] = "Host=localhost;Database=dokoon_test;Username=test;Password=test",
            ["Identity:FixedOtpCode"] = fixedCode,
            ["Identity:SmsProvider"] = smsProvider,
        }).Build();
        var env = Substitute.For<IHostEnvironment>();
        env.EnvironmentName.Returns(environment);

        var services = new ServiceCollection();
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

    [Fact]
    public void A_unit_of_work_is_registered_for_the_module()
    {
        using var sp = Build("Development", null);
        using var scope = sp.CreateScope();
        scope.ServiceProvider.GetKeyedService<Dokoon.BuildingBlocks.Application.IUnitOfWork>("Identity").ShouldNotBeNull();
    }
}

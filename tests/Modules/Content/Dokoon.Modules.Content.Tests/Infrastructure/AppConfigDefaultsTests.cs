using Dokoon.Modules.Content.Application.Abstractions;
using Dokoon.Modules.Content.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Content.Tests.Infrastructure;

/// <summary>The app config the owner sets through settings until the admin panel (B-56) exists.</summary>
public sealed class AppConfigDefaultsTests
{
    private static ServiceProvider Services(Dictionary<string, string?> settings)
    {
        settings["Database:ConnectionString"] = "Host=localhost;Database=unused";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new ServiceCollection().AddContentInfrastructure(configuration).BuildServiceProvider();
    }

    [Fact]
    public void Without_settings_both_maps_are_enabled_and_neshan_is_the_default()
    {
        using var services = Services([]);

        var defaults = services.GetRequiredService<IAppConfigDefaults>().Defaults;

        defaults.Maps.ShouldBe(["neshan", "balad"]);
        defaults.DefaultMap.ShouldBe("neshan");
    }

    [Fact]
    public void A_maps_setting_replaces_the_default_list_instead_of_adding_to_it()
    {
        using var services = Services(new() { ["Content:AppConfig:Maps:0"] = "balad", ["Content:AppConfig:DefaultMap"] = "balad" });

        services.GetRequiredService<IAppConfigDefaults>().Defaults.Maps.ShouldBe(["balad"]);
    }

    [Fact]
    public void Settings_that_the_domain_would_refuse_fail_validation_instead_of_answering_500_later()
    {
        using var services = Services(new() { ["Content:AppConfig:Features:" + new string('f', 65)] = "true" });

        Should.Throw<OptionsValidationException>(() => services.GetRequiredService<IOptions<AppConfigDefaultsOptions>>().Value);
    }
}

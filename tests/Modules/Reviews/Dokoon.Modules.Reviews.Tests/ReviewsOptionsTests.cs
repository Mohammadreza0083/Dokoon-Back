using Dokoon.Modules.Reviews.Endpoints;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Reviews.Tests;

public sealed class ReviewsOptionsTests
{
    [Theory]
    [InlineData("EligibilityDays", "0")]
    [InlineData("EligibilityDays", "366")]
    public async Task Invalid_setting_rejects_host_startup(string key, string value)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:ConnectionString"] = "Host=localhost;Database=dokoon_options_test",
            [$"Reviews:{key}"] = value,
        });
        new ReviewsModule().AddServices(builder.Services, builder.Configuration, builder.Environment);
        using var host = builder.Build();

        await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));
    }
}

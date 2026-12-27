using Dokoon.Modules.Promotions.Endpoints;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Promotions.Tests;

public sealed class PromotionsOptionsTests
{
    [Theory]
    [InlineData("FailedLookupLimit", "2")]
    [InlineData("FailedLookupLimit", "51")]
    [InlineData("FailedLookupWindowMinutes", "0")]
    [InlineData("FailedLookupWindowMinutes", "61")]
    [InlineData("ReservationSweepMinutes", "14")]
    [InlineData("ReservationSweepMinutes", "1441")]
    public async Task Invalid_setting_rejects_host_startup(string key, string value)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:ConnectionString"] = "Host=localhost;Database=dokoon_options_test",
            [$"Promotions:{key}"] = value,
        });
        new PromotionsModule().AddServices(builder.Services, builder.Configuration, builder.Environment);
        using var host = builder.Build();

        await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync());
    }
}

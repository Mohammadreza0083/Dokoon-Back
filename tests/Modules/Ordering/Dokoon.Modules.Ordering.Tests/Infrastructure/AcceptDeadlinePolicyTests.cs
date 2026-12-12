using System.Globalization;
using Dokoon.Modules.Ordering.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Ordering.Tests.Infrastructure;

public sealed class AcceptDeadlinePolicyTests
{
    [Fact]
    public void Default_accept_timeout_is_600_seconds()
    {
        var options = new AcceptDeadlineOptions();
        options.AcceptTimeoutSeconds.ShouldBe(600);
        new AcceptDeadlinePolicy(Options.Create(options)).AcceptTimeoutSec.ShouldBe(600);
    }

    [Theory]
    [InlineData(59, false)]
    [InlineData(60, true)]
    [InlineData(600, true)]
    [InlineData(3600, true)]
    [InlineData(3601, false)]
    public void Configured_accept_timeout_must_be_between_60_and_3600_seconds(int seconds, bool valid)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Ordering:AcceptTimeoutSeconds"] = seconds.ToString(CultureInfo.InvariantCulture) }).Build();
        var options = new AcceptDeadlineOptions();
        configuration.GetSection("Ordering").Bind(options);
        options.AcceptTimeoutSeconds.ShouldBe(seconds);

        var result = new AcceptDeadlineOptionsValidator().Validate(Options.DefaultName, options);
        result.Succeeded.ShouldBe(valid);
        result.Failed.ShouldBe(!valid);
        if (valid)
            new AcceptDeadlinePolicy(Options.Create(options)).AcceptTimeoutSec.ShouldBe(seconds);
    }
}

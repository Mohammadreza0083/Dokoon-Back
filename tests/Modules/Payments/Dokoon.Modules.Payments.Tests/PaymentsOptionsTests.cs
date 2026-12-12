using Dokoon.Modules.Payments.Infrastructure;
using Microsoft.Extensions.Hosting;
using NSubstitute;

namespace Dokoon.Modules.Payments.Tests;

public sealed class PaymentsOptionsTests
{
    [Fact]
    public void ReturnUrl_outside_the_allow_list_is_invalid()
    {
        var validator = ProductionValidator();
        var options = ValidOptions();
        validator.Validate(null, options).Succeeded.ShouldBeTrue();
        options.ReturnUrl = "https://other.example.test/return";

        validator.Validate(null, options).Failed.ShouldBeTrue();
    }

    [Fact]
    public void Http_CallbackBaseUrl_in_production_is_invalid()
    {
        var validator = ProductionValidator();
        var options = ValidOptions();
        validator.Validate(null, options).Succeeded.ShouldBeTrue();
        options.CallbackBaseUrl = "http://api.example.test";

        validator.Validate(null, options).Failed.ShouldBeTrue();
    }

    private static PaymentsOptions ValidOptions() => new()
    {
        CallbackBaseUrl = "https://api.example.test",
        ReturnUrl = "https://app.example.test/return",
        AllowedReturnUrls = ["https://app.example.test/return"],
    };

    private static PaymentsOptionsValidator ProductionValidator()
    {
        var host = Substitute.For<IHostEnvironment>();
        host.EnvironmentName.Returns(Environments.Production);
        return new PaymentsOptionsValidator(host);
    }
}

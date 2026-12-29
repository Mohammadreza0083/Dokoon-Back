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

    [Theory]
    [InlineData("ir.loghmechiapp.customer://pay", true)]
    [InlineData("ir.loghmechiapp.restaurant://pay", true)]
    [InlineData("ir.loghmechiapp.courier://pay", true)]
    [InlineData("https://loghmechiapp.ir/pay", true)]
    [InlineData("ir.loghmechiapp.other://pay", false)]
    [InlineData("dokoon://pay", false)]
    [InlineData("javascript:alert(1)", false)]
    public void ReturnUrl_accepts_only_https_and_the_app_schemes(string url, bool valid)
    {
        var options = ValidOptions();
        options.ReturnUrl = url;
        options.AllowedReturnUrls = [url];

        ProductionValidator().Validate(null, options).Succeeded.ShouldBe(valid);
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

    [Theory]
    [InlineData("https://panel.loghmechiapp.ir/reports", "ir.loghmechiapp.restaurant://reports", true)]
    [InlineData("https://panel.loghmechiapp.ir/reports", "ir.loghmechiapp.customer://reports", false)]
    [InlineData("http://panel.loghmechiapp.ir/reports", "ir.loghmechiapp.restaurant://reports", false)]
    public void Debt_return_urls_require_correct_allowlisted_schemes(string web, string android, bool valid)
    {
        var options = ValidOptions();
        options.DebtWebReturnUrl = web;
        options.DebtAndroidReturnUrl = android;
        options.AllowedReturnUrls = [options.ReturnUrl!, web, android];

        ProductionValidator().Validate(null, options).Succeeded.ShouldBe(valid);
    }

    [Fact]
    public void The_empty_values_compose_passes_for_unset_settings_keep_a_cash_only_host_valid()
    {
        var options = new PaymentsOptions
        {
            CallbackBaseUrl = "",
            ReturnUrl = "",
            DebtWebReturnUrl = "",
            DebtAndroidReturnUrl = "",
            AllowedReturnUrls = ["", "", ""],
        };

        ProductionValidator().Validate(null, options).Succeeded.ShouldBeTrue();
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

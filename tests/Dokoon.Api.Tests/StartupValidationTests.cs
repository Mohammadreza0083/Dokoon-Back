using Dokoon.Api.Tests.Infrastructure;

namespace Dokoon.Api.Tests;

public sealed class StartupValidationTests
{
    private static string AllMessages(Exception e)
    {
        var parts = new List<string>();
        for (Exception? x = e; x is not null; x = x.InnerException)
        {
            parts.Add(x.Message);
            if (x is AggregateException agg) parts.AddRange(agg.InnerExceptions.Select(i => i.Message));
        }
        return string.Join(" | ", parts);
    }

    private static string StartFailure(string env, Dictionary<string, string?> overrides)
    {
        using var f = new DokoonApiFactory(env, overrides);
        return AllMessages(Should.Throw<Exception>(() => f.CreateClient()));
    }

    [Theory]
    [InlineData("Database:ConnectionString")]
    [InlineData("Redis:ConnectionString")]
    [InlineData("Storage:Endpoint")]
    [InlineData("Storage:AccessKey")]
    [InlineData("Storage:SecretKey")]
    [InlineData("Storage:Bucket")]
    [InlineData("Storage:PublicEndpoint")]
    public void Missing_required_setting_fails_startup_naming_the_key(string key)
        => StartFailure("Production", new() { [key] = "" }).ShouldContain(key);

    [Fact]
    public void A_plain_http_public_storage_endpoint_fails_startup_in_production()
        => StartFailure("Production", new() { ["Storage:PublicEndpoint"] = "http://media.dokoon.test" }).ShouldContain("Storage:PublicEndpoint");

    [Fact]
    public void Wildcard_cors_origin_fails_startup()
        => StartFailure("Production", new() { ["Cors:AllowedOrigins:0"] = "*" }).ShouldContain("Cors:AllowedOrigins");

    [Fact]
    public void Plain_http_cors_origin_fails_startup_in_production()
        => StartFailure("Production", new() { ["Cors:AllowedOrigins:0"] = "http://loghmechiapp.ir" }).ShouldContain("Cors:AllowedOrigins");

    [Fact]
    public void A_fixed_otp_code_fails_startup_in_production_without_echoing_the_code()
    {
        var message = StartFailure("Production", new() { ["Identity:FixedOtpCode"] = "1234" });
        message.ShouldContain("Identity:FixedOtpCode");
        message.ShouldNotContain("1234");
    }

    [Fact]
    public void Development_rejects_a_fixed_otp_with_non_ascii_digits()
        => StartFailure("Development", new() { ["Identity:FixedOtpCode"] = "\u06F1\u06F2\u06F3\u06F4" })
            .ShouldContain("Identity:FixedOtpCode");

    [Theory]
    [InlineData("Abc123+/xy")]
    [InlineData("Abc123+/xyz0")]
    [InlineData("Abc123+/xy=")]
    [InlineData("Abc123+/xy ")]
    [InlineData(" ")]
    [InlineData("Abc123+/xy\u06F1")]
    public void An_invalid_android_app_hash_fails_startup_without_echoing_it(string hash)
    {
        var message = StartFailure("Development", new() { ["Identity:Sms:AndroidAppHash"] = hash });
        message.ShouldContain("Identity:Sms:AndroidAppHash");
        if (hash.Length > 1) message.ShouldNotContain(hash);
    }

    [Fact]
    public void The_fake_sms_provider_fails_startup_in_production()
        => StartFailure("Production", new() { ["Identity:SmsProvider"] = "Fake" }).ShouldContain("Identity:SmsProvider");

    [Fact]
    public void Development_may_use_a_fixed_otp_code_and_the_fake_sms_provider()
    {
        using var f = new DokoonApiFactory("Development", new() { ["Identity:FixedOtpCode"] = "1234", ["Identity:SmsProvider"] = "Fake" });
        Should.NotThrow(() => f.CreateClient());
    }

    [Fact]
    public void Valid_settings_start_without_touching_the_database()
    {
        using var f = new DokoonApiFactory("Production");
        Should.NotThrow(() => f.CreateClient());
    }
}

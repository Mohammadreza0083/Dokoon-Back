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
    public void Missing_required_setting_fails_startup_naming_the_key(string key)
        => StartFailure("Production", new() { [key] = "" }).ShouldContain(key);

    [Fact]
    public void Wildcard_cors_origin_fails_startup()
        => StartFailure("Production", new() { ["Cors:AllowedOrigins:0"] = "*" }).ShouldContain("Cors:AllowedOrigins");

    [Fact]
    public void Plain_http_cors_origin_fails_startup_in_production()
        => StartFailure("Production", new() { ["Cors:AllowedOrigins:0"] = "http://dokoonapp.ir" }).ShouldContain("Cors:AllowedOrigins");

    [Fact]
    public void Valid_settings_start_without_touching_the_database()
    {
        using var f = new DokoonApiFactory("Production");
        Should.NotThrow(() => f.CreateClient());
    }
}

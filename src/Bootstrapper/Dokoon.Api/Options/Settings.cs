using Microsoft.Extensions.Options;

namespace Dokoon.Api.Options;

/// <summary>A settings section that can say what is wrong with itself.</summary>
internal interface IValidatedSettings
{
    static abstract string Section { get; }

    /// <summary>Each failure starts with "Section:Key". Never includes the value: it may be a secret.</summary>
    IEnumerable<string> Failures(IHostEnvironment environment);
}

internal sealed class DatabaseOptions : IValidatedSettings
{
    public static string Section => "Database";

    public string? ConnectionString { get; set; }

    public IEnumerable<string> Failures(IHostEnvironment environment) => Settings.Required(Section, (nameof(ConnectionString), ConnectionString));
}

internal sealed class RedisOptions : IValidatedSettings
{
    public static string Section => "Redis";

    public string? ConnectionString { get; set; }

    public IEnumerable<string> Failures(IHostEnvironment environment) => Settings.Required(Section, (nameof(ConnectionString), ConnectionString));
}

internal sealed class StorageOptions : IValidatedSettings
{
    public static string Section => "Storage";

    public string? Endpoint { get; set; }
    public string? AccessKey { get; set; }
    public string? SecretKey { get; set; }
    public string? Bucket { get; set; }

    /// <summary>The address clients use for signed URLs; the internal Endpoint is not reachable from outside.</summary>
    public string? PublicEndpoint { get; set; }

    public IEnumerable<string> Failures(IHostEnvironment environment)
    {
        var missing = Settings.Required(Section,
            (nameof(Endpoint), Endpoint), (nameof(AccessKey), AccessKey), (nameof(SecretKey), SecretKey), (nameof(Bucket), Bucket)).ToList();

        if (!string.IsNullOrWhiteSpace(Endpoint) && !Uri.TryCreate(Endpoint, UriKind.Absolute, out _))
        {
            missing.Add($"{Section}:{nameof(Endpoint)} must be an absolute URL");
        }

        // Fail closed outside Development: without it signed URLs would point at the internal host.
        if (string.IsNullOrWhiteSpace(PublicEndpoint))
        {
            if (!environment.IsDevelopment())
            {
                missing.Add($"{Section}:{nameof(PublicEndpoint)} is required outside Development");
            }
        }
        else if (!Uri.TryCreate(PublicEndpoint, UriKind.Absolute, out var url)
                 || (url.Scheme != Uri.UriSchemeHttps && !environment.IsDevelopment()))
        {
            missing.Add($"{Section}:{nameof(PublicEndpoint)} must be an absolute https URL outside Development");
        }

        return missing;
    }
}

internal sealed class CorsSettings : IValidatedSettings
{
    public static string Section => "Cors";

    public string[] AllowedOrigins { get; set; } = [];

    public IEnumerable<string> Failures(IHostEnvironment environment)
    {
        const string key = "Cors:AllowedOrigins";
        if (AllowedOrigins.Length == 0 && !environment.IsDevelopment())
        {
            yield return $"{key} is required";
        }

        foreach (var origin in AllowedOrigins)
        {
            // An origin is scheme://host[:port] exactly: no wildcard, path or trailing slash.
            if (origin.Contains('*', StringComparison.Ordinal)
                || !Uri.TryCreate(origin, UriKind.Absolute, out var uri)
                || !string.Equals(uri.GetLeftPart(UriPartial.Authority), origin, StringComparison.Ordinal))
            {
                yield return $"{key} contains '{origin}', which is not an exact origin";
            }
            else if (uri.Scheme != Uri.UriSchemeHttps && !(environment.IsDevelopment() && uri.IsLoopback))
            {
                yield return $"{key} contains '{origin}', which must use https";
            }
        }
    }
}

internal static class Settings
{
    public static IEnumerable<string> Required(string section, params (string Key, string? Value)[] values)
        => values.Where(v => string.IsNullOrWhiteSpace(v.Value)).Select(v => $"{section}:{v.Key} is required").ToArray();

    private sealed class Validator<T>(IHostEnvironment environment) : IValidateOptions<T> where T : class, IValidatedSettings
    {
        public ValidateOptionsResult Validate(string? name, T options)
        {
            var failures = options.Failures(environment).ToList();
            return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
        }
    }

    private static void AddSettings<T>(this IServiceCollection services) where T : class, IValidatedSettings
    {
        services.AddSingleton<IValidateOptions<T>, Validator<T>>();
        services.AddOptions<T>().BindConfiguration(T.Section).ValidateOnStart();
    }

    /// <summary>Fail closed: a missing or unsafe setting stops the application at start-up.</summary>
    public static IServiceCollection AddDokoonSettings(this IServiceCollection services)
    {
        services.AddSettings<DatabaseOptions>();
        services.AddSettings<RedisOptions>();
        services.AddSettings<StorageOptions>();
        services.AddSettings<CorsSettings>();
        return services;
    }
}

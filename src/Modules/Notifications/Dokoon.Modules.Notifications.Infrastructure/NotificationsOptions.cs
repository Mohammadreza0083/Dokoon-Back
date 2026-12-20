using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Notifications.Infrastructure;

public sealed class NotificationsOptions
{
    public int RetentionDays { get; set; } = 90;
    public int MaxPushSubscriptionsPerRestaurant { get; set; } = 10;
    public NotificationFcmOptions Fcm { get; set; } = new();
    public NotificationWebPushOptions WebPush { get; set; } = new();
    public NotificationSmsOptions Sms { get; set; } = new();
}

public sealed class NotificationFcmOptions
{
    public string? ProjectId { get; set; }
    public string BaseUrl { get; set; } = "https://fcm.googleapis.com";
    public string? ServiceAccountJson { get; set; }
}

public sealed class NotificationWebPushOptions
{
    public string? Subject { get; set; }
    public string? PrivateKey { get; set; }
    public string? PublicKey { get; set; }
}

public sealed class NotificationSmsOptions
{
    public Dictionary<string, string> Templates { get; set; } = new(StringComparer.Ordinal);
}

public sealed class NotificationsOptionsValidator : IValidateOptions<NotificationsOptions>
{
    public ValidateOptionsResult Validate(string? name, NotificationsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        if (options.RetentionDays is < 7 or > 365)
        {
            failures.Add("Notifications:RetentionDays must be between 7 and 365.");
        }

        if (options.MaxPushSubscriptionsPerRestaurant is < 1 or > 50)
        {
            failures.Add("Notifications:MaxPushSubscriptionsPerRestaurant must be between 1 and 50.");
        }

        if (!Uri.TryCreate(options.Fcm.BaseUrl, UriKind.Absolute, out var fcm) || fcm.Scheme != Uri.UriSchemeHttps)
        {
            failures.Add("Notifications:Fcm:BaseUrl must be an absolute HTTPS URL.");
        }

        if (!string.IsNullOrWhiteSpace(options.WebPush.Subject)
            && (!Uri.TryCreate(options.WebPush.Subject, UriKind.Absolute, out var subject)
                || (subject.Scheme != Uri.UriSchemeMailto && subject.Scheme != Uri.UriSchemeHttps)))
        {
            failures.Add("Notifications:WebPush:Subject must be a mailto or HTTPS URL.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

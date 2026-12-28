using System.Security.Cryptography;
using Dokoon.Modules.Notifications.Contracts;
using Dokoon.Modules.Notifications.Infrastructure.Push;
using Microsoft.Extensions.Logging;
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
    public List<string> AllowedHosts { get; set; } = [];
    public string? PrivateKey { get; set; }
    public string? PublicKey { get; set; }
}

public sealed class NotificationSmsOptions
{
    public Dictionary<string, string> Templates { get; set; } = new(StringComparer.Ordinal);

    internal string? ConfiguredTemplate(string kind)
        => Templates.TryGetValue(kind, out var template) && !string.IsNullOrWhiteSpace(template)
            && !string.Equals(template.Trim(), "CHANGE_ME", StringComparison.OrdinalIgnoreCase) ? template.Trim() : null;
}

public sealed partial class NotificationsOptionsValidator(ILogger<NotificationsOptionsValidator>? logger = null) : IValidateOptions<NotificationsOptions>
{
    private static readonly string[] RequiredSmsKinds =
    [
        NotificationKinds.OrderRejected,
        NotificationKinds.OrderCanceledByRestaurant,
        NotificationKinds.OrderExpired,
        NotificationKinds.PaymentRefunded,
    ];

    [LoggerMessage(Level = LogLevel.Warning, Message = "SMS template is not configured for {Kind}.")]
    private static partial void MissingSmsTemplate(ILogger logger, string kind);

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

        if (!Uri.TryCreate(options.Fcm.BaseUrl, UriKind.Absolute, out var fcm) || fcm.Scheme != Uri.UriSchemeHttps
            || fcm.UserInfo.Length > 0 || fcm.Query.Length > 0 || fcm.Fragment.Length > 0)
        {
            failures.Add("Notifications:Fcm:BaseUrl must be an absolute HTTPS URL.");
        }

        if (!string.IsNullOrWhiteSpace(options.WebPush.Subject)
            && (!Uri.TryCreate(options.WebPush.Subject, UriKind.Absolute, out var subject)
                || (subject.Scheme != Uri.UriSchemeMailto && subject.Scheme != Uri.UriSchemeHttps)))
        {
            failures.Add("Notifications:WebPush:Subject must be a mailto or HTTPS URL.");
        }

        if (options.WebPush.AllowedHosts.Exists(host => !WebPushSubscription.ValidHostPattern(host)))
        {
            failures.Add("Notifications:WebPush:AllowedHosts must contain DNS host patterns.");
        }

        if (!string.IsNullOrWhiteSpace(options.WebPush.Subject) && !HasValidVapidKey(options.WebPush))
        {
            failures.Add("Notifications:WebPush requires a valid P-256 key pair.");
        }

        if (!string.IsNullOrWhiteSpace(options.Fcm.ProjectId) && !HasValidFcmCredential(options.Fcm))
        {
            failures.Add("Notifications:Fcm requires a valid service account.");
        }

        if (logger is not null)
        {
            foreach (var kind in RequiredSmsKinds)
            {
                if (options.Sms.ConfiguredTemplate(kind) is null)
                {
                    MissingSmsTemplate(logger, kind);
                }
            }
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static bool HasValidVapidKey(NotificationWebPushOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.PrivateKey) || string.IsNullOrWhiteSpace(options.PublicKey))
        {
            return false;
        }

        try
        {
            using var key = VapidSigner.CreateKey(options);
            using var verifier = ECDsa.Create(PushKeyEncoding.DecodePublic(System.Buffers.Text.Base64Url.DecodeFromChars(options.PublicKey)));
            var signature = key.SignData("VAPID key check"u8, HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            return verifier.VerifyData("VAPID key check"u8, signature, HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch (Exception error) when (error is FormatException or ArgumentException or CryptographicException)
        {
            return false;
        }
    }

    private static bool HasValidFcmCredential(NotificationFcmOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.ServiceAccountJson))
        {
            return false;
        }

        try
        {
            _ = FcmAccessTokenProvider.CreateCredential(options);
            return true;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return false;
        }
    }
}

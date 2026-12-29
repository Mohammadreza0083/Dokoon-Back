using Dokoon.Modules.Notifications.Contracts;
using Dokoon.Modules.Notifications.Domain;
using Dokoon.Modules.Notifications.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Notifications.Tests;

public sealed class SmsTemplateDiagnosticsTests
{
    private static readonly string[] RequiredKinds =
    [
        NotificationKinds.OrderRejected,
        NotificationKinds.OrderCanceledByRestaurant,
        NotificationKinds.OrderExpired,
        NotificationKinds.PaymentRefunded,
    ];

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("CHANGE_ME")]
    public void Missing_blank_and_placeholder_template_ids_are_visible_without_rejecting_startup(string? template)
    {
        var options = new NotificationsOptions();
        if (template is not null)
        {
            foreach (var kind in RequiredKinds)
            {
                options.Sms.Templates[kind] = template;
            }
        }

        var logger = new RecordingLogger();
        using var services = new ServiceCollection().AddSingleton<ILogger<NotificationsOptionsValidator>>(logger).BuildServiceProvider();
        var validator = ActivatorUtilities.CreateInstance<NotificationsOptionsValidator>(services);

        validator.Validate(null, options).Succeeded.ShouldBeTrue();
        logger.Warnings.Count.ShouldBe(RequiredKinds.Length);
        foreach (var kind in RequiredKinds)
        {
            logger.Warnings.ShouldContain(message => message.EndsWith(kind + ".", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Configured_template_ids_are_not_logged()
    {
        var options = new NotificationsOptions();
        foreach (var kind in RequiredKinds)
        {
            options.Sms.Templates[kind] = "configured-template";
        }

        var logger = new RecordingLogger();
        using var services = new ServiceCollection().AddSingleton<ILogger<NotificationsOptionsValidator>>(logger).BuildServiceProvider();
        var validator = ActivatorUtilities.CreateInstance<NotificationsOptionsValidator>(services);

        validator.Validate(null, options).Succeeded.ShouldBeTrue();
        logger.Warnings.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("CHANGE_ME")]
    public async Task Unconfigured_sms_does_not_resolve_a_recipient(string? template)
    {
        var options = new NotificationsOptions();
        if (template is not null)
        {
            options.Sms.Templates[NotificationKinds.OrderRejected] = template;
        }

        // Resolution must return before reading a phone number or order, or touching the provider.
        var notifier = new SmsNotifier(null!, null!, null!, Options.Create(options), null!);
        var notification = Notification.Create(NotificationAudience.Customer, Guid.NewGuid(), NotificationKinds.OrderRejected,
            "Fixture", "Fixture", null, Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UnixEpoch);

        (await notifier.ResolveAsync(notification, CancellationToken.None)).ShouldBeNull();
    }

    private sealed class RecordingLogger : ILogger<NotificationsOptionsValidator>
    {
        public List<string> Warnings { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Warning;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel)) Warnings.Add(formatter(state, exception));
        }
    }
}

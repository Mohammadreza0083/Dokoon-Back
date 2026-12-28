using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Notifications.Application.Abstractions;
using Dokoon.Modules.Notifications.Contracts;
using Dokoon.Modules.Notifications.Domain;
using Dokoon.Modules.Notifications.Infrastructure.Push;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel.Text;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Notifications.Infrastructure;

public sealed class SmsNotifier(ITransactionalSms sms, IUserDirectory users, IOrderNotificationInfo orders,
    IOptions<NotificationsOptions> options, NotificationTargetProtector protector) : ISmsNotifier
{
    public async Task<SmsTarget?> ResolveAsync(Notification notification, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(notification);
        if (notification.Audience == NotificationAudience.Restaurant
            || !options.Value.Sms.Templates.TryGetValue(notification.Kind, out var template)
            || string.IsNullOrWhiteSpace(template)
            || await users.PhoneOfAsync(notification.RecipientId, ct) is not { Length: > 0 } phone)
        {
            return null;
        }

        IReadOnlyList<string> tokens = [];
        if (notification.Audience == NotificationAudience.Customer)
        {
            if (notification.TargetId is not { } orderId || await orders.GetAsync(orderId, ct) is not { } order)
            {
                return null;
            }

            tokens = [order.Number];
            if (notification.Kind == NotificationKinds.PaymentRefunded)
            {
                if (notification.RefundAmountToman is not { } amount)
                {
                    return null;
                }

                tokens = [order.Number, PersianText.FormatToman(amount)];
            }
        }

        if (notification.Kind == NotificationKinds.ShebaChangeRejected)
        {
            // The body is the reviewer's reason; the provider template supplies the words around it.
            tokens = [notification.Body];
        }

        return new SmsTarget(protector.Hash("sms", phone), phone, template, tokens);
    }

    public async Task<PushOutcome> SendAsync(SmsTarget target, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(target);
        try
        {
            await sms.SendAsync(target.Phone, target.Template, target.Tokens, ct);
            return PushOutcome.Sent;
        }
        catch (TransactionalSmsException)
        {
            return PushOutcome.TransientFailure;
        }
    }
}

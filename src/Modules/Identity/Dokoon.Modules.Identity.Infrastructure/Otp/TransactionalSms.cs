using Dokoon.Modules.Identity.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Identity.Infrastructure.Otp;

internal sealed class TransactionalSms(IServiceProvider services, IOptions<IdentityOptions> identity) : ITransactionalSms
{
    public async Task SendAsync(string phone, string templateId, IReadOnlyList<string> tokens, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var settings = identity.Value;
        try
        {
            await GetSender(settings.SmsProvider).SendAsync(phone, templateId, tokens, ct);
        }
        catch (SmsDeliveryException) when (!string.IsNullOrWhiteSpace(settings.SmsFallbackProvider))
        {
            ct.ThrowIfCancellationRequested();
            await GetSender(settings.SmsFallbackProvider).SendAsync(phone, templateId, tokens, ct);
        }
    }

    private ITransactionalSms GetSender(string provider) => provider switch
    {
        IdentityOptions.KavenegarSmsProvider => services.GetRequiredService<KavenegarSmsSender>(),
        IdentityOptions.SmsIrSmsProvider => services.GetRequiredService<SmsIrSmsSender>(),
        _ => services.GetRequiredService<FakeSmsSender>(),
    };
}

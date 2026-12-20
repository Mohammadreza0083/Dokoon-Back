using System.Collections.Concurrent;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Infrastructure.Otp;

/// <summary>Keeps sent codes in memory for tests and local runs. Never registered in Production.</summary>
public sealed class FakeSmsSender : ISmsSender, ITransactionalSms
{
    private readonly ConcurrentQueue<(string Phone, string Code)> _sent = new();

    public IReadOnlyList<(string Phone, string Code)> Sent => _sent.ToArray();

    public Task SendAsync(string phone, string templateId, IReadOnlyList<string> tokens, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }

    public Task SendOtpAsync(PhoneNumber phone, string code, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(phone);
        _sent.Enqueue((phone.Value, code));
        return Task.CompletedTask;
    }
}

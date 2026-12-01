using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Infrastructure.Otp;

/// <summary>Keeps sent codes in memory for tests and local runs. Never registered in Production.</summary>
public sealed class FakeSmsSender : ISmsSender
{
    public IReadOnlyList<(string Phone, string Code)> Sent => throw new NotImplementedException("B-11");

    public Task SendOtpAsync(PhoneNumber phone, string code, CancellationToken ct) => throw new NotImplementedException("B-11");
}

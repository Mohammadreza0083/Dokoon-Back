// TDD skeleton (E8)
using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Infrastructure.Gateways;

public sealed class ZarinpalGateway : IPaymentGateway
{
    public string Kind => GatewayKinds.Zarinpal;
    public bool IsConfigured => throw new NotImplementedException();
    public bool SupportsRefund => throw new NotImplementedException();

    public Task<Result<GatewayStart>> StartAsync(GatewayStartRequest request, CancellationToken ct) => throw new NotImplementedException();

    public GatewayCallback? ParseCallback(IReadOnlyDictionary<string, string> query) => throw new NotImplementedException();

    public Task<Result<GatewayVerification>> VerifyAsync(GatewayVerifyRequest request, CancellationToken ct) => throw new NotImplementedException();

    public Task<Result<GatewayInquiry>> InquireAsync(string providerRef, long amountRial, CancellationToken ct) => throw new NotImplementedException();

    public Task<Result<GatewayRefundResult>> RefundAsync(GatewayRefundRequest request, CancellationToken ct) => throw new NotImplementedException();
}

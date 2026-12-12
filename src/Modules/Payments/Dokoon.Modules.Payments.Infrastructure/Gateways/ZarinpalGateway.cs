// TDD skeleton (E8)
using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Payments.Infrastructure.Gateways;

public sealed class ZarinpalGateway(IOptions<PaymentsOptions> options) : IPaymentGateway
{
    public string Kind => GatewayKinds.Zarinpal;

    /// <summary>The merchant credential comes only from the environment, never from the database.</summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Value.Gateways.Zarinpal.MerchantId);

    public bool SupportsRefund => false;

    public Task<Result<GatewayStart>> StartAsync(GatewayStartRequest request, CancellationToken ct) => throw new NotImplementedException();

    public GatewayCallback? ParseCallback(IReadOnlyDictionary<string, string> query) => throw new NotImplementedException();

    public Task<Result<GatewayVerification>> VerifyAsync(GatewayVerifyRequest request, CancellationToken ct) => throw new NotImplementedException();

    public Task<Result<GatewayInquiry>> InquireAsync(string providerRef, long amountRial, CancellationToken ct) => throw new NotImplementedException();

    public Task<Result<GatewayRefundResult>> RefundAsync(GatewayRefundRequest request, CancellationToken ct) => throw new NotImplementedException();
}

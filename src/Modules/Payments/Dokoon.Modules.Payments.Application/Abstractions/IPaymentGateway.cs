using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Application.Abstractions;

public interface IPaymentGateway
{
    string Kind { get; }
    bool IsConfigured { get; }
    bool SupportsRefund { get; }
    bool InquiryConfirmsAmount => true;

    /// <summary>Whether <see cref="RefundAsync"/> may return less than the paid amount. Undeclared means no.</summary>
    bool SupportsPartialRefund => false;

    /// <summary>
    /// One-way fingerprint of the deployed credential and endpoint. Null when the plugin cannot be
    /// connection-tested or has no credential, so an unknown plugin can never count as tested.
    /// </summary>
    string? CredentialFingerprint => null;
    Task<Result<GatewayStart>> StartAsync(GatewayStartRequest request, CancellationToken ct);
    GatewayCallback? ParseCallback(IReadOnlyDictionary<string, string> query);
    Task<Result<GatewayVerification>> VerifyAsync(GatewayVerifyRequest request, CancellationToken ct);
    Task<Result<GatewayInquiry>> InquireAsync(string providerRef, long amountRial, CancellationToken ct);
    Task<Result<GatewayRefundResult>> RefundAsync(GatewayRefundRequest request, CancellationToken ct);
}

/// <summary>The plugin set: every gateway kind the application knows, keyed by its kind.</summary>
public interface IPaymentGatewayRegistry
{
    IReadOnlyList<IPaymentGateway> All { get; }

    IPaymentGateway? Find(string kind);
}

public sealed record GatewayStartRequest(Guid PaymentId, long AmountRial, Uri CallbackUrl, string? Mobile);
public sealed record GatewayStart(string ProviderRef, Uri RedirectUrl);
public sealed record GatewayCallback(string ProviderRef, bool ReportedSuccess);
public sealed record GatewayVerifyRequest(string ProviderRef, long AmountRial);
public enum GatewayPaymentState { Unknown, Pending, PaidUnverified, Verified, Failed, Reversed }
public sealed record GatewayInquiry(GatewayPaymentState State, long AmountRial);
public sealed record GatewayRefundRequest(string ProviderRef, string? RefNumber, long AmountRial);
public sealed record GatewayRefundResult(string RefundRef);

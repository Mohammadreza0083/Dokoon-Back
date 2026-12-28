using System.Text.Json;
using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Payments.Infrastructure.Gateways;

/// <summary>
/// Zarinpal v4 plugin. The merchant id comes only from the environment; amounts go out in rial
/// (toman x 10) with currency IRR and the callback query is never trusted without a verify.
/// </summary>
public sealed partial class ZarinpalGateway(
    IHttpClientFactory clients, IOptions<PaymentsOptions> options, ILogger<ZarinpalGateway> logger) : IPaymentGateway
{
    private const int RequestOk = 100;
    private const int VerifyOk = 100;
    private const int VerifyAlready = 101;
    private const string Description = "Order payment";

    public string Kind => GatewayKinds.Zarinpal;

    /// <summary>The merchant credential comes only from the environment, never from the database.</summary>
    public bool IsConfigured => ConfiguredMerchantId is not null;

    public string? CredentialFingerprint => GatewayCredential.Fingerprint(Kind, Settings.BaseUrl, ConfiguredMerchantId);

    public bool SupportsRefund => false;

    public bool InquiryConfirmsAmount => false;

    private ZarinpalOptions Settings => options.Value.Gateways.Zarinpal;

    private string? MerchantId => Settings.MerchantId;

    private string? ConfiguredMerchantId => string.IsNullOrWhiteSpace(MerchantId) || MerchantId == "CHANGE_ME"
        ? null : MerchantId;

    private HttpClient Client => clients.CreateClient($"payments-{Kind}");

    public async Task<Result<GatewayStart>> StartAsync(GatewayStartRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (ConfiguredMerchantId is not { } merchantId)
        {
            return PaymentErrors.GatewayNotConfigured;
        }

        var metadata = new Dictionary<string, object?> { ["order_id"] = request.PaymentId.ToString() };
        if (!string.IsNullOrWhiteSpace(request.Mobile))
        {
            metadata["mobile"] = request.Mobile;
        }

        var payload = new Dictionary<string, object?>
        {
            ["merchant_id"] = merchantId,
            ["amount"] = request.AmountRial,
            ["currency"] = "IRR",
            ["description"] = Description,
            ["callback_url"] = request.CallbackUrl.ToString(),
            ["metadata"] = metadata,
        };

        var response = await GatewayHttp.PostAsync(Client, logger, "pg/v4/payment/request.json", payload, ct);
        if (response.IsFailure)
        {
            return response.Error;
        }

        var data = Data(response.Value);
        var authority = GatewayHttp.Text(data, "authority");
        if (GatewayHttp.Int32(data, "code") != RequestOk || !IsAuthority(authority))
        {
            return PaymentErrors.GatewayError;
        }

        return new GatewayStart(authority!, Redirect($"pg/StartPay/{authority}"));
    }

    public GatewayCallback? ParseCallback(IReadOnlyDictionary<string, string> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var authority = Find(query, "Authority");
        var status = Find(query, "Status")?.ToUpperInvariant();
        return IsAuthority(authority) && status is "OK" or "NOK"
            ? new GatewayCallback(authority!, status == "OK")
            : null;
    }

    public async Task<Result<GatewayVerification>> VerifyAsync(GatewayVerifyRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (ConfiguredMerchantId is not { } merchantId)
        {
            return PaymentErrors.GatewayNotConfigured;
        }

        var payload = new Dictionary<string, object?>
        {
            ["merchant_id"] = merchantId,
            ["amount"] = request.AmountRial,
            ["authority"] = request.ProviderRef,
        };
        var response = await GatewayHttp.PostAsync(Client, logger, "pg/v4/payment/verify.json", payload, ct);
        if (response.IsFailure)
        {
            return response.Error;
        }

        var data = Data(response.Value);
        var code = GatewayHttp.Int32(data, "code");
        if (code == int.MinValue)
        {
            var error = GatewayHttp.Int32(Property(response.Value, "errors"), "code");
            if (error is not (-50 or -51 or -54))
            {
                return PaymentErrors.GatewayError;
            }

            code = error;
        }

        var paid = code is VerifyOk or VerifyAlready;
        if (!paid)
        {
            LogVerifyDeclined(logger, code);
        }

        return new GatewayVerification(paid, GatewayHttp.Int64(data, "amount") ?? request.AmountRial,
            GatewayHttp.BoundedReference(data, "ref_id"),
            GatewayHttp.MaskCard(GatewayHttp.Text(data, "card_pan")));
    }

    public async Task<Result<GatewayInquiry>> InquireAsync(string providerRef, long amountRial, CancellationToken ct)
    {
        if (ConfiguredMerchantId is not { } merchantId)
        {
            return PaymentErrors.GatewayNotConfigured;
        }

        var payload = new Dictionary<string, object?> { ["merchant_id"] = merchantId, ["authority"] = providerRef };
        var response = await GatewayHttp.PostAsync(Client, logger, "pg/v4/payment/inquiry.json", payload, ct);
        if (response.IsFailure)
        {
            return response.Error;
        }

        var data = Data(response.Value);
        if (GatewayHttp.Int32(data, "code") != RequestOk)
        {
            return PaymentErrors.GatewayError;
        }

        var state = (GatewayHttp.Text(data, "status") ?? string.Empty).ToUpperInvariant() switch
        {
            "VERIFIED" => GatewayPaymentState.Verified,
            "PAID" => GatewayPaymentState.PaidUnverified,
            "IN_BANK" => GatewayPaymentState.Pending,
            "FAILED" => GatewayPaymentState.Failed,
            "REVERSED" => GatewayPaymentState.Reversed,
            _ => GatewayPaymentState.Unknown,
        };
        return new GatewayInquiry(state, amountRial);
    }

    public Task<Result<GatewayRefundResult>> RefundAsync(GatewayRefundRequest request, CancellationToken ct)
        => Task.FromResult<Result<GatewayRefundResult>>(PaymentErrors.GatewayError);

    private static JsonElement Data(JsonElement root) => Property(root, "data");

    private static JsonElement Property(JsonElement root, string name)
        => root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value) ? value : default;

    private static bool IsAuthority(string? value)
        => value is { Length: > 0 and <= 128 } && value.All(char.IsAsciiLetterOrDigit);

    private Uri Redirect(string path)
        => new($"{Settings.BaseUrl.AbsoluteUri.TrimEnd('/')}/{path}", UriKind.Absolute);

    private static string? Find(IReadOnlyDictionary<string, string> query, string key)
        => query.TryGetValue(key, out var value)
            ? value
            : query.FirstOrDefault(pair => string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase)).Value;

    [LoggerMessage(EventId = 9212, Level = LogLevel.Warning, Message = "Zarinpal verify declined with code {Code}")]
    private static partial void LogVerifyDeclined(ILogger logger, int code);
}

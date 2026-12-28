using System.Globalization;
using System.Text.Json;
using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Payments.Infrastructure.Gateways;

/// <summary>
/// Zibal plugin. The merchant comes only from the environment; amounts go out in rial
/// (toman x 10) and the callback query is never trusted without a server-side verify.
/// </summary>
public sealed partial class ZibalGateway(
    IHttpClientFactory clients, IOptions<PaymentsOptions> options, ILogger<ZibalGateway> logger) : IPaymentGateway
{
    private const int RequestOk = 100;
    private const int VerifyOk = 100;
    private const int VerifyAlready = 201;

    public string Kind => GatewayKinds.Zibal;

    /// <summary>The merchant credential comes only from the environment, never from the database.</summary>
    public bool IsConfigured => ConfiguredMerchant is not null;

    public string? CredentialFingerprint => GatewayCredential.Fingerprint(Kind, Settings.BaseUrl, ConfiguredMerchant);

    public bool SupportsRefund => false;

    private ZibalOptions Settings => options.Value.Gateways.Zibal;

    private string? Merchant => Settings.Merchant;

    private string? ConfiguredMerchant => string.IsNullOrWhiteSpace(Merchant) || Merchant == "CHANGE_ME"
        ? null : Merchant;

    private HttpClient Client => clients.CreateClient($"payments-{Kind}");

    public async Task<Result<GatewayStart>> StartAsync(GatewayStartRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (ConfiguredMerchant is not { } merchant)
        {
            return PaymentErrors.GatewayNotConfigured;
        }

        var payload = new Dictionary<string, object?>
        {
            ["merchant"] = merchant,
            ["amount"] = request.AmountRial,
            ["callbackUrl"] = request.CallbackUrl.ToString(),
            ["orderId"] = request.PaymentId.ToString(),
        };
        if (!string.IsNullOrWhiteSpace(request.Mobile))
        {
            payload["mobile"] = request.Mobile;
        }

        var response = await GatewayHttp.PostAsync(Client, logger, "v1/request", payload, ct);
        if (response.IsFailure)
        {
            return response.Error;
        }

        var trackId = GatewayHttp.Text(response.Value, "trackId");
        if (GatewayHttp.Int32(response.Value, "result") != RequestOk || !IsTrackId(trackId))
        {
            return PaymentErrors.GatewayError;
        }

        return new GatewayStart(trackId!, Redirect($"start/{trackId}"));
    }

    public GatewayCallback? ParseCallback(IReadOnlyDictionary<string, string> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var trackId = Find(query, "trackId");
        var success = Find(query, "success");
        return IsTrackId(trackId) && success is "1" or "0"
            ? new GatewayCallback(trackId!, success == "1")
            : null;
    }

    public async Task<Result<GatewayVerification>> VerifyAsync(GatewayVerifyRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (ConfiguredMerchant is not { } merchant)
        {
            return PaymentErrors.GatewayNotConfigured;
        }

        if (!long.TryParse(request.ProviderRef, NumberStyles.None, CultureInfo.InvariantCulture, out var trackId))
        {
            return PaymentErrors.GatewayError;
        }

        var response = await GatewayHttp.PostAsync(Client, logger,
            "v1/verify", new Dictionary<string, object?> { ["merchant"] = merchant, ["trackId"] = trackId }, ct);
        if (response.IsFailure)
        {
            return response.Error;
        }

        var result = GatewayHttp.Int32(response.Value, "result");
        if (result == int.MinValue)
        {
            return PaymentErrors.GatewayError;
        }

        var paid = result is VerifyOk or VerifyAlready;
        if (!paid)
        {
            LogVerifyDeclined(logger, result);
        }

        var amount = GatewayHttp.Int64(response.Value, "amount");
        if (result == VerifyAlready && amount is null)
        {
            // An already-verified reply can omit the amount. Ask for the gateway's recorded amount.
            var inquiry = await InquireAsync(request.ProviderRef, request.AmountRial, ct);
            if (inquiry.IsFailure || inquiry.Value.State != GatewayPaymentState.Verified)
            {
                return PaymentErrors.GatewayError;
            }

            amount = inquiry.Value.AmountRial;
        }

        if (paid && amount is null)
        {
            return PaymentErrors.GatewayError;
        }

        return new GatewayVerification(paid, amount ?? 0, GatewayHttp.BoundedReference(response.Value, "refNumber"),
            GatewayHttp.MaskCard(GatewayHttp.Text(response.Value, "cardNumber")));
    }

    public async Task<Result<GatewayInquiry>> InquireAsync(string providerRef, long amountRial, CancellationToken ct)
    {
        if (ConfiguredMerchant is not { } merchant)
        {
            return PaymentErrors.GatewayNotConfigured;
        }

        if (!long.TryParse(providerRef, NumberStyles.None, CultureInfo.InvariantCulture, out var trackId))
        {
            return PaymentErrors.GatewayError;
        }

        var response = await GatewayHttp.PostAsync(Client, logger,
            "v1/inquiry", new Dictionary<string, object?> { ["merchant"] = merchant, ["trackId"] = trackId }, ct);
        if (response.IsFailure)
        {
            return response.Error;
        }

        if (GatewayHttp.Int32(response.Value, "result") != RequestOk)
        {
            return PaymentErrors.GatewayError;
        }

        var status = GatewayHttp.Int32(response.Value, "status");
        if (status is int.MinValue or -2)
        {
            return PaymentErrors.GatewayError;
        }

        var state = status switch
        {
            -1 => GatewayPaymentState.Pending,
            1 => GatewayPaymentState.Verified,
            2 => GatewayPaymentState.PaidUnverified,
            3 => GatewayPaymentState.Failed,
            _ => GatewayPaymentState.Unknown,
        };
        var amount = GatewayHttp.Int64(response.Value, "amount");
        return state == GatewayPaymentState.Verified && amount is null
            ? PaymentErrors.GatewayError
            : new GatewayInquiry(state, amount ?? 0);
    }

    public Task<Result<GatewayRefundResult>> RefundAsync(GatewayRefundRequest request, CancellationToken ct)
        => Task.FromResult<Result<GatewayRefundResult>>(PaymentErrors.GatewayError);

    private static bool IsTrackId(string? value)
        => value is { Length: <= 19 }
           && long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0;

    private Uri Redirect(string path)
        => new($"{Settings.BaseUrl.AbsoluteUri.TrimEnd('/')}/{path}", UriKind.Absolute);

    private static string? Find(IReadOnlyDictionary<string, string> query, string key)
        => query.TryGetValue(key, out var value)
            ? value
            : query.FirstOrDefault(pair => string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase)).Value;

    [LoggerMessage(EventId = 9211, Level = LogLevel.Warning, Message = "Zibal verify declined with result {Result}")]
    private static partial void LogVerifyDeclined(ILogger logger, int result);
}

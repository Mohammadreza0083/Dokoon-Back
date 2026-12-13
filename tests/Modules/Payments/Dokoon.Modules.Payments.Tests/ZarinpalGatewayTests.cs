using System.Text.Json;
using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Infrastructure.Gateways;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Tests;

public sealed class ZarinpalGatewayTests
{
    private const string Authority = "A00000000000000000000000000000418027";
    private const string RequestPath = "/pg/v4/payment/request.json";
    private const string VerifyPath = "/pg/v4/payment/verify.json";
    private const string InquiryPath = "/pg/v4/payment/inquiry.json";
    private const long AmountRial = 1_234_570;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Start_posts_the_rial_v4_request_and_builds_the_redirect()
    {
        using var harness = new GatewayTestHarness("zarinpal", "https://zarinpal.example.test");
        var gateway = harness.Create<ZarinpalGateway>();
        var id = Ids.New();
        var callback = new Uri("https://api.example.test/v1/payments/callback/zarinpal");
        harness.Stub.Script(RequestPath, $$$"""{"data":{"code":100,"authority":"{{{Authority}}}"}}""");

        var started = await gateway.StartAsync(new(id, AmountRial, callback, "09120000000"), Ct);

        started.IsSuccess.ShouldBeTrue();
        started.Value.ProviderRef.ShouldBe(Authority);
        started.Value.RedirectUrl.AbsoluteUri.ShouldBe($"https://zarinpal.example.test/pg/StartPay/{Authority}");
        using var sent = JsonDocument.Parse(harness.Stub.Calls.ShouldHaveSingleItem().Body);
        var description = sent.RootElement.GetProperty("description").GetString();
        description.ShouldNotBeNullOrWhiteSpace();
        harness.AssertPost(RequestPath, $$$"""
            {"merchant_id":"{{{harness.Merchant}}}","amount":1234570,"currency":"IRR","description":{{{JsonSerializer.Serialize(description)}}},"callback_url":"{{{callback}}}","metadata":{"order_id":"{{{id}}}","mobile":"09120000000"}}
            """);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(101)]
    public async Task Verify_posts_the_rial_amount_and_authority_and_recognizes_paid_codes(int code)
    {
        using var harness = new GatewayTestHarness("zarinpal", "https://zarinpal.example.test");
        var gateway = harness.Create<ZarinpalGateway>();
        harness.Stub.Script(VerifyPath, $$$"""
            {"data":{"code":{{{code}}},"ref_id":123456789,"card_pan":"123456******7890"}}
            """);

        var verified = await gateway.VerifyAsync(new(Authority, AmountRial), Ct);

        verified.IsSuccess.ShouldBeTrue();
        verified.Value.ShouldBe(new GatewayVerification(true, AmountRial, "123456789", "123456******7890"));
        harness.AssertPost(VerifyPath, $$"""{"merchant_id":"{{harness.Merchant}}","amount":1234570,"authority":"{{Authority}}"}""");
    }

    [Fact]
    public async Task Verify_decline_is_unpaid_and_logs_exclude_merchant_and_full_authority()
    {
        using var harness = new GatewayTestHarness("zarinpal", "https://zarinpal.example.test");
        var gateway = harness.Create<ZarinpalGateway>();
        harness.Stub.Script(VerifyPath, $$$"""
            {"data":{"code":-51,"message":"{{{harness.Merchant}}} {{{Authority}}}"}}
            """);

        var verified = await gateway.VerifyAsync(new(Authority, AmountRial), Ct);

        verified.IsSuccess.ShouldBeTrue();
        verified.Value.Paid.ShouldBeFalse();
        harness.Stub.Calls.ShouldHaveSingleItem();
        harness.Logs.AssertRedacted(harness.Merchant, Authority);
    }

    [Theory]
    [InlineData("VERIFIED", GatewayPaymentState.Verified)]
    [InlineData("PAID", GatewayPaymentState.PaidUnverified)]
    [InlineData("IN_BANK", GatewayPaymentState.Pending)]
    [InlineData("FAILED", GatewayPaymentState.Failed)]
    [InlineData("REVERSED", GatewayPaymentState.Reversed)]
    public async Task Inquiry_posts_merchant_and_authority_and_maps_the_v4_status(string status, GatewayPaymentState state)
    {
        using var harness = new GatewayTestHarness("zarinpal", "https://zarinpal.example.test");
        var gateway = harness.Create<ZarinpalGateway>();
        harness.Stub.Script(InquiryPath, $$$"""
            {"data":{"code":100,"status":"{{{status}}}"}}
            """);

        var inquiry = await gateway.InquireAsync(Authority, AmountRial, Ct);

        inquiry.IsSuccess.ShouldBeTrue();
        inquiry.Value.ShouldBe(new GatewayInquiry(state, AmountRial));
        harness.AssertPost(InquiryPath, $$"""{"merchant_id":"{{harness.Merchant}}","authority":"{{Authority}}"}""");
    }

    [Fact]
    public async Task Verify_timeout_returns_gateway_error_without_retry()
    {
        using var harness = new GatewayTestHarness("zarinpal", "https://zarinpal.example.test", TimeSpan.FromMilliseconds(100));
        var gateway = harness.Create<ZarinpalGateway>();
        harness.Stub.Script(VerifyPath, """{"data":{"code":100}}""", delay: TimeSpan.FromSeconds(2));

        var verified = await gateway.VerifyAsync(new(Authority, AmountRial), Ct);

        verified.IsSuccess.ShouldBeFalse();
        verified.Error.Code.ShouldBe("GATEWAY_ERROR");
        harness.Stub.Calls.ShouldHaveSingleItem();
        harness.Logs.AssertRedacted(harness.Merchant, Authority);
    }

    [Theory]
    [InlineData("OK", true)]
    [InlineData("NOK", false)]
    public void Callback_reads_authority_and_maps_ok_and_nok(string status, bool reportedSuccess)
    {
        using var harness = new GatewayTestHarness("zarinpal", "https://zarinpal.example.test");
        var gateway = harness.Create<ZarinpalGateway>();
        var query = new Dictionary<string, string> { ["Authority"] = Authority, ["Status"] = status };

        gateway.ParseCallback(query).ShouldBe(new GatewayCallback(Authority, reportedSuccess));
        query.Remove("Authority");
        gateway.ParseCallback(query).ShouldBeNull();
    }
}

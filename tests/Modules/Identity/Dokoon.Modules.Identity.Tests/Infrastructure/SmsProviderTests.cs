using System.Net;
using System.Text;
using System.Text.Json;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Infrastructure.Otp;
using Microsoft.Extensions.Logging.Abstractions;

namespace Dokoon.Modules.Identity.Tests.Infrastructure;

/// <summary>Records every request and answers with a canned response.</summary>
public sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
{
    public List<(HttpRequestMessage Request, string? Body)> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add((request, request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));
        return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}

/// <summary>E3 T5 (owner decision 10): request shape and error mapping of Kavenegar and sms.ir.</summary>
public sealed class SmsProviderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly string Key = "k" + Guid.NewGuid().ToString("N"); // synthetic, built at run time
    private static readonly PhoneNumber Phone = PhoneNumber.Create("09121234567").Value;
    private const string KavenegarOk = """{"return":{"status":200,"message":"ok"},"entries":[{"messageid":1,"status":1}]}""";
    private const string SmsIrOk = """{"status":1,"message":"ok","data":{"messageId":1,"cost":1}}""";

    private static KavenegarSmsSender Kavenegar(StubHandler handler)
        => new(new HttpClient(handler), new KavenegarOptions { ApiKey = Key, Template = "dokoon-verify" }, new SmsOptions());

    private static SmsIrSmsSender SmsIr(StubHandler handler)
        => new(new HttpClient(handler), new SmsIrOptions { ApiKey = Key, TemplateId = 123456, ParameterName = "CODE" }, new SmsOptions());

    [Fact]
    public async Task Kavenegar_sends_a_verify_lookup_with_the_key_in_the_path()
    {
        var handler = new StubHandler(HttpStatusCode.OK, KavenegarOk);

        await Kavenegar(handler).SendOtpAsync(Phone, "4821", Ct);

        var request = handler.Requests.ShouldHaveSingleItem().Request;
        request.Method.ShouldBe(HttpMethod.Get);
        request.RequestUri!.GetLeftPart(UriPartial.Path).ShouldBe($"https://api.kavenegar.com/v1/{Key}/verify/lookup.json");
        request.RequestUri.Query.ShouldBe("?receptor=09121234567&token=4821&template=dokoon-verify");
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, """{"return":{"status":403,"message":"invalid key"},"entries":null}""")]
    [InlineData(HttpStatusCode.OK, """{"return":{"status":418,"message":"no credit"},"entries":null}""")]
    [InlineData(HttpStatusCode.OK, "not json")]
    public async Task Kavenegar_failure_throws_without_secrets(HttpStatusCode status, string body)
    {
        var error = await Should.ThrowAsync<SmsDeliveryException>(() => Kavenegar(new StubHandler(status, body)).SendOtpAsync(Phone, "4821", Ct));

        error.Provider.ShouldBe(KavenegarSmsSender.Name);
        error.ToString().ShouldNotContain(Key);
        error.ToString().ShouldNotContain("09121234567");
        error.ToString().ShouldNotContain("4821");
    }

    [Fact]
    public async Task SmsIr_posts_the_verify_template_with_the_key_header()
    {
        var handler = new StubHandler(HttpStatusCode.OK, SmsIrOk);

        await SmsIr(handler).SendOtpAsync(Phone, "4821", Ct);

        var (request, body) = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Post);
        request.RequestUri!.ToString().ShouldBe("https://api.sms.ir/v1/send/verify");
        request.Headers.GetValues("X-API-KEY").ShouldBe([Key]);
        request.RequestUri.ToString().ShouldNotContain(Key);
        using var json = JsonDocument.Parse(body!);
        json.RootElement.GetProperty("mobile").GetString().ShouldBe("09121234567");
        json.RootElement.GetProperty("templateId").GetInt32().ShouldBe(123456);
        var parameter = json.RootElement.GetProperty("parameters").EnumerateArray().ShouldHaveSingleItem();
        parameter.GetProperty("name").GetString().ShouldBe("CODE");
        parameter.GetProperty("value").GetString().ShouldBe("4821");
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, """{"status":0,"message":"invalid key","data":null}""")]
    [InlineData(HttpStatusCode.OK, """{"status":101,"message":"bad template","data":null}""")]
    public async Task SmsIr_failure_throws_without_secrets(HttpStatusCode status, string body)
    {
        var error = await Should.ThrowAsync<SmsDeliveryException>(() => SmsIr(new StubHandler(status, body)).SendOtpAsync(Phone, "4821", Ct));

        error.Provider.ShouldBe(SmsIrSmsSender.Name);
        error.ToString().ShouldNotContain(Key);
        error.ToString().ShouldNotContain("4821");
    }

    private sealed class Throwing(Exception error) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromException<HttpResponseMessage>(error);
    }

    [Fact]
    public async Task A_transport_failure_becomes_a_delivery_failure()
    {
        var sender = new SmsIrSmsSender(new HttpClient(new Throwing(new HttpRequestException("connection refused"))), new SmsIrOptions { ApiKey = Key, TemplateId = 1 }, new SmsOptions());

        await Should.ThrowAsync<SmsDeliveryException>(() => sender.SendOtpAsync(Phone, "4821", Ct));
    }

    [Fact]
    public async Task Fallback_is_not_used_when_the_primary_succeeds()
    {
        var primary = Substitute.For<ISmsSender>();
        var secondary = Substitute.For<ISmsSender>();

        await new FallbackSmsSender(primary, secondary, NullLogger<FallbackSmsSender>.Instance).SendOtpAsync(Phone, "4821", Ct);

        await primary.Received(1).SendOtpAsync(Phone, "4821", Arg.Any<CancellationToken>());
        await secondary.DidNotReceive().SendOtpAsync(Arg.Any<PhoneNumber>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Fallback_sends_through_the_secondary_when_the_primary_fails()
    {
        var primary = Substitute.For<ISmsSender>();
        primary.SendOtpAsync(Arg.Any<PhoneNumber>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Task.FromException(new SmsDeliveryException("Kavenegar", 500)));
        var secondary = Substitute.For<ISmsSender>();

        await new FallbackSmsSender(primary, secondary, NullLogger<FallbackSmsSender>.Instance).SendOtpAsync(Phone, "4821", Ct);

        await secondary.Received(1).SendOtpAsync(Phone, "4821", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Fallback_fails_when_both_providers_fail()
    {
        var primary = Substitute.For<ISmsSender>();
        primary.SendOtpAsync(Arg.Any<PhoneNumber>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Task.FromException(new SmsDeliveryException("Kavenegar", 500)));
        var secondary = Substitute.For<ISmsSender>();
        secondary.SendOtpAsync(Arg.Any<PhoneNumber>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Task.FromException(new SmsDeliveryException("SmsIr", 0)));

        await Should.ThrowAsync<SmsDeliveryException>(() => new FallbackSmsSender(primary, secondary, NullLogger<FallbackSmsSender>.Instance).SendOtpAsync(Phone, "4821", Ct));
    }

    [Fact]
    public async Task Fallback_never_swallows_cancellation()
    {
        var primary = Substitute.For<ISmsSender>();
        primary.SendOtpAsync(Arg.Any<PhoneNumber>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Task.FromException(new OperationCanceledException()));
        var secondary = Substitute.For<ISmsSender>();

        await Should.ThrowAsync<OperationCanceledException>(() => new FallbackSmsSender(primary, secondary, NullLogger<FallbackSmsSender>.Instance).SendOtpAsync(Phone, "4821", Ct));
        await secondary.DidNotReceive().SendOtpAsync(Arg.Any<PhoneNumber>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }
}

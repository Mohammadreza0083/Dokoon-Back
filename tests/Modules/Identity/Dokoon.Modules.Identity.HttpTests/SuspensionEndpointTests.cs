using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Dokoon.Modules.Identity.Application.Suspension;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Infrastructure.Otp;
using Mediator;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Modules.Identity.HttpTests;

/// <summary>E3 T1 (B-15): a suspension takes effect on the very next request.</summary>
public sealed class SuspensionEndpointTests(IdentityApiFixture fx) : IClassFixture<IdentityApiFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task SuspendAsync(Guid userId)
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new SuspendUserCommand(userId, SuspensionReasons.Banned), Ct);
        result.IsSuccess.ShouldBeTrue();
    }

    private static HttpRequestMessage Logout(string bearer)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/v1/auth/logout") { Content = JsonContent.Create(new { }) };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        return req;
    }

    [Fact]
    public async Task Next_request_after_suspension_is_401()
    {
        var c = fx.Api.Client();
        var body = await (await c.SignIn("/v1/auth/otp/request", "/v1/auth/otp/verify", IdentityApiFixture.NewPhone())).Json();
        var access = body.GetProperty("accessToken").GetString()!;
        var refresh = body.GetProperty("refreshToken").GetString()!;
        var userId = Guid.Parse(body.GetProperty("user").GetProperty("id").GetString()!);

        await SuspendAsync(userId);

        (await c.SendAsync(Logout(access), Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await c.PostAsJsonAsync("/v1/auth/refresh", new { refreshToken = refresh }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_suspended_number_gets_the_generic_otp_answer_and_no_sms()
    {
        var c = fx.Api.Client();
        var phone = IdentityApiFixture.NewPhone();
        var body = await (await c.SignIn("/v1/auth/otp/request", "/v1/auth/otp/verify", phone)).Json();
        await SuspendAsync(Guid.Parse(body.GetProperty("user").GetProperty("id").GetString()!));
        var sms = fx.Api.Services.GetRequiredService<FakeSmsSender>();
        var before = sms.Sent.Count(s => s.Phone == phone);

        // Wait out the resend cooldown is not needed: the suspended branch answers before it.
        var res = await c.RequestCode("/v1/auth/otp/request", phone);
        var unknown = await c.RequestCode("/v1/auth/otp/request", IdentityApiFixture.NewPhone());

        res.StatusCode.ShouldBe(unknown.StatusCode);
        (await res.Content.ReadAsStringAsync(Ct)).ShouldBe(await unknown.Content.ReadAsStringAsync(Ct));
        sms.Sent.Count(s => s.Phone == phone).ShouldBe(before);
    }
}

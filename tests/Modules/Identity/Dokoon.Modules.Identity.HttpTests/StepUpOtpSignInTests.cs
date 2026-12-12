using System.Net;
using System.Net.Http.Json;
using Dokoon.Modules.Identity.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Modules.Identity.HttpTests;

public sealed class StepUpOtpSignInTests(IdentityApiFixture fx) : IClassFixture<IdentityApiFixture>
{
    [Fact]
    public async Task A_sheba_change_code_cannot_sign_in()
    {
        var ct = TestContext.Current.CancellationToken;
        var phone = IdentityApiFixture.NewPhone();
        using var client = fx.Api.Client();
        using var signIn = await client.SignIn("/v1/auth/otp/request", "/v1/auth/otp/verify", phone);
        signIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        var userId = (await signIn.Json()).GetProperty("user").GetProperty("id").GetGuid();

        // Sign-in and Sheba change have separate resend cooldowns for the same phone.
        await using (var scope = fx.Api.Services.CreateAsyncScope())
        {
            var otp = scope.ServiceProvider.GetRequiredService<IStepUpOtp>();
            (await otp.RequestAsync(userId, OtpPurpose.ShebaChange, null, null, ct)).IsSuccess.ShouldBeTrue();
        }

        using var result = await client.PostAsJsonAsync("/v1/auth/otp/verify", new { phone, code = IdentityApiFixture.Code }, ct);
        result.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await result.Json()).GetProperty("code").GetString().ShouldBe("OTP_INVALID");
        result.Headers.Contains("Set-Cookie").ShouldBeFalse();
        await using var verification = fx.Api.Services.CreateAsyncScope();
        var stepUp = verification.ServiceProvider.GetRequiredService<IStepUpOtp>();
        (await stepUp.ConfirmAsync(userId, OtpPurpose.ShebaChange, IdentityApiFixture.Code, ct)).IsSuccess.ShouldBeTrue();
    }
}

using System.Security.Claims;
using System.Text.Json;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.BuildingBlocks.Web.Tests;

public sealed class AuthHttpHelpersTests
{
    private static readonly Error WrongCode = new("OTP_INVALID", "wrong", ErrorKind.Validation);
    private static readonly Dictionary<string, int> CourierStatuses = new(StringComparer.Ordinal) { ["OTP_INVALID"] = 401 };

    [Fact]
    public async Task A_contract_specific_status_overrides_the_kind_but_keeps_the_body()
    {
        var (status, json) = await Execute(WrongCode.ToProblem(CourierStatuses));

        status.ShouldBe(401);
        json.GetProperty("code").GetString().ShouldBe("OTP_INVALID");
        json.GetProperty("message").GetString().ShouldBe("wrong");
    }

    [Fact]
    public async Task Codes_without_an_override_keep_the_default_status()
    {
        var (status, json) = await Execute(CommonErrors.RateLimited.ToProblem(CourierStatuses));

        status.ShouldBe(429);
        json.GetProperty("code").GetString().ShouldBe("RATE_LIMITED");
    }

    [Fact]
    public async Task Generic_result_with_overrides_maps_success_and_failure()
    {
        Result<int> ok = 5;
        Result<int> failed = WrongCode;

        (await ExecuteStatus(ok.ToHttpResult(v => Results.Ok(new { v }), CourierStatuses))).ShouldBe(200);
        (await ExecuteStatus(failed.ToHttpResult(v => Results.Ok(new { v }), CourierStatuses))).ShouldBe(401);
    }

    [Fact]
    public async Task Plain_result_maps_success_and_failure()
    {
        (await ExecuteStatus(Result.Success().ToHttpResult(Results.NoContent))).ShouldBe(204);
        (await ExecuteStatus(((Result)CommonErrors.Forbidden).ToHttpResult(Results.NoContent))).ShouldBe(403);
    }

    [Fact]
    public void Session_id_is_read_from_the_sid_claim()
    {
        var sid = Guid.CreateVersion7();
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(AccessClaims.SessionId, sid.ToString())], "test"));

        AccessClaims.SessionIdOf(user).ShouldBe(sid);
        AccessClaims.SessionIdOf(new ClaimsPrincipal(new ClaimsIdentity())).ShouldBe(Guid.Empty);
        AccessClaims.SessionIdOf(new ClaimsPrincipal(new ClaimsIdentity([new Claim(AccessClaims.SessionId, "not-a-guid")], "test"))).ShouldBe(Guid.Empty);
    }

    [Fact]
    public void Session_cookies_follow_the_host_prefix_rules()
    {
        var context = new DefaultHttpContext();

        SessionCookie.Write(context.Response, "access-value", "refresh-value");

        var cookies = context.Response.Headers.SetCookie.Select(c => c!).ToArray();
        cookies.Length.ShouldBe(2);
        foreach (var (name, value) in new[] { (SessionCookie.Name, "access-value"), (SessionCookie.RefreshName, "refresh-value") })
        {
            var cookie = cookies.Single(c => c.StartsWith(name + "=", StringComparison.Ordinal)).ToLowerInvariant();
            cookie.ShouldStartWith($"{name.ToLowerInvariant()}={value}");
            cookie.ShouldContain("path=/");
            cookie.ShouldContain("secure");
            cookie.ShouldContain("httponly");
            cookie.ShouldContain("samesite=strict");
            cookie.ShouldContain("max-age=2592000");
            cookie.ShouldNotContain("domain=");
        }
    }

    [Fact]
    public void Clearing_expires_both_cookies()
    {
        var context = new DefaultHttpContext();

        SessionCookie.Clear(context.Response);

        var cookies = context.Response.Headers.SetCookie.Select(c => c!.ToLowerInvariant()).ToArray();
        cookies.ShouldContain(c => c.StartsWith(SessionCookie.Name.ToLowerInvariant() + "=;") && c.Contains("expires=thu, 01 jan 1970"));
        cookies.ShouldContain(c => c.StartsWith(SessionCookie.RefreshName.ToLowerInvariant() + "=;") && c.Contains("expires=thu, 01 jan 1970"));
    }

    [Fact]
    public void The_refresh_cookie_is_read_back()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Cookie = $"{SessionCookie.RefreshName}=refresh-value; other=1";

        SessionCookie.ReadRefresh(context.Request).ShouldBe("refresh-value");
        SessionCookie.ReadRefresh(new DefaultHttpContext().Request).ShouldBeNull();
    }

    private static async Task<int> ExecuteStatus(IResult result)
    {
        var ctx = NewContext();
        await result.ExecuteAsync(ctx);
        return ctx.Response.StatusCode;
    }

    private static async Task<(int Status, JsonElement Json)> Execute(IResult result)
    {
        var ctx = NewContext();
        await result.ExecuteAsync(ctx);
        ctx.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(ctx.Response.Body);
        return (ctx.Response.StatusCode, doc.RootElement.Clone());
    }

    private static DefaultHttpContext NewContext() => new()
    {
        RequestServices = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider(),
        Response = { Body = new MemoryStream() },
    };
}

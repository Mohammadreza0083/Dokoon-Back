using Dokoon.BuildingBlocks.Web.Security;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Dokoon.BuildingBlocks.Web.Tests;

public sealed class AdminRefreshCsrfTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("different-fixture-token", false)]
    [InlineData("fixture-token", true)]
    public async Task Admin_refresh_with_expired_access_requires_the_host_only_token(string? browserToken, bool authorized)
    {
        const string origin = "https://admin.example.invalid";
        const string headerToken = "fixture-token";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Cors:AllowedOrigins:0"] = origin,
        }).Build();

        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/v1/admin/auth/refresh";
        context.Request.Headers.Origin = origin;
        context.Request.Headers[SessionCookie.ClientHeader] = "admin-web";
        context.Request.Headers[SessionCookie.CsrfHeader] = headerToken;
        var cookies = $"{SessionCookie.AdminRefreshName}=refresh-fixture; {SessionCookie.ReadableCsrfCookie}={headerToken}; " +
            $"{SessionCookie.CsrfCookie}=antiforgery-fixture";
        if (browserToken is not null)
        {
            cookies += $"; __Host-loghmechi_admin_refresh_xsrf={browserToken}";
        }

        context.Request.Headers.Cookie = cookies;
        var filter = new CookieCsrfFilter(Substitute.For<IAntiforgery>(), config, NullLogger<CookieCsrfFilter>.Instance);
        const string proceeded = "proceeded";
        var result = await filter.InvokeAsync(new DefaultEndpointFilterInvocationContext(context),
            _ => ValueTask.FromResult<object?>(proceeded));

        Equals(result, proceeded).ShouldBe(authorized);
        if (!authorized)
        {
            Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode.ShouldBe(StatusCodes.Status403Forbidden);
            Assert.IsType<ProblemDetails>(Assert.IsAssignableFrom<IValueHttpResult>(result).Value)
                .Extensions["code"].ShouldBe("CSRF_INVALID");
        }
    }
}

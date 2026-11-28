using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Serilog.Core;
using Serilog.Events;

namespace Dokoon.Api.Tests.Infrastructure;

/// <summary>Lets a test choose the TCP peer address via X-Test-Remote-IP (outermost middleware, test-only).</summary>
internal sealed class TestRemoteIpStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use((ctx, n) =>
        {
            if (ctx.Request.Headers.TryGetValue("X-Test-Remote-IP", out var ip)) ctx.Connection.RemoteIpAddress = IPAddress.Parse(ip!);
            return n(ctx);
        });
        next(app);
    };
}

using System.Security.Claims;
using Dokoon.BuildingBlocks.Application.Idempotency;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Dokoon.BuildingBlocks.Web.Tests;

/// <summary>What happens around a handler that committed while the client was already gone, and on replay.</summary>
public sealed class IdempotencyEndpointFilterAbortTests
{
    private readonly IIdempotencyStore _store = Substitute.For<IIdempotencyStore>();

    [Fact]
    public async Task A_client_that_drops_after_the_handler_still_completes_the_claim()
    {
        StartClaim();
        using var abort = new CancellationTokenSource();
        var context = Context("retry-key", abort.Token);
        var response = TypedResults.Created("/v1/orders/1", new { id = 1 });

        await new IdempotencyEndpointFilter(_store, required: true).InvokeAsync(
            EndpointFilterInvocationContext.Create(context),
            _ =>
            {
                abort.Cancel();
                return ValueTask.FromResult<object?>(response);
            });

        // A completed response must outlive the aborted request; otherwise every retry sees the claim.
        await _store.Received(1).CompleteAsync(Arg.Any<string>(), "retry-key", StatusCodes.Status201Created,
            Arg.Any<string>(), Arg.Is<CancellationToken>(token => !token.IsCancellationRequested), "/v1/orders/1");
        await _store.DidNotReceiveWithAnyArgs().ReleaseAsync(default!, default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_client_that_drops_after_a_failed_handler_still_releases_the_claim()
    {
        StartClaim();
        using var abort = new CancellationTokenSource();
        var context = Context("retry-key", abort.Token);
        var failure = new InvalidOperationException("Endpoint failed");

        var thrown = await Should.ThrowAsync<InvalidOperationException>(() =>
            new IdempotencyEndpointFilter(_store, required: true).InvokeAsync(
                EndpointFilterInvocationContext.Create(context),
                _ =>
                {
                    abort.Cancel();
                    throw failure;
                }).AsTask());

        thrown.ShouldBeSameAs(failure);
        await _store.Received(1).ReleaseAsync(Arg.Any<string>(), "retry-key",
            Arg.Is<CancellationToken>(token => !token.IsCancellationRequested));
    }

    [Fact]
    public async Task A_replayed_created_response_keeps_its_location()
    {
        _store.BeginAsync(Arg.Any<string>(), "retry-key", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new IdempotencyBegin.Replay(StatusCodes.Status201Created, "{\"id\":1}", "/v1/orders/1"));
        var context = Context("retry-key", CancellationToken.None);

        var result = await new IdempotencyEndpointFilter(_store, required: true).InvokeAsync(
            EndpointFilterInvocationContext.Create(context), _ => throw new InvalidOperationException("Handler must not run"));
        await ((IResult)result!).ExecuteAsync(context);

        context.Response.StatusCode.ShouldBe(StatusCodes.Status201Created);
        context.Response.Headers.Location.ToString().ShouldBe("/v1/orders/1");
        context.Response.Headers["Idempotent-Replayed"].ToString().ShouldBe("true");
        context.Response.ContentType.ShouldStartWith("application/json");
    }

    [Fact]
    public async Task A_replayed_problem_response_uses_the_problem_content_type()
    {
        _store.BeginAsync(Arg.Any<string>(), "retry-key", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new IdempotencyBegin.Replay(StatusCodes.Status409Conflict, "{\"code\":\"ORDER_STATE_CONFLICT\"}"));
        var context = Context("retry-key", CancellationToken.None);

        var result = await new IdempotencyEndpointFilter(_store, required: true).InvokeAsync(
            EndpointFilterInvocationContext.Create(context), _ => throw new InvalidOperationException("Handler must not run"));
        await ((IResult)result!).ExecuteAsync(context);

        context.Response.StatusCode.ShouldBe(StatusCodes.Status409Conflict);
        context.Response.ContentType.ShouldStartWith("application/problem+json");
    }

    private void StartClaim()
        => _store.BeginAsync(Arg.Any<string>(), "retry-key", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new IdempotencyBegin.Started());

    private static DefaultHttpContext Context(string key, CancellationToken requestAborted)
    {
        var services = new ServiceCollection();
        services.AddOptions();
        services.AddLogging();
        var context = new DefaultHttpContext
        {
            RequestServices = services.BuildServiceProvider(),
            RequestAborted = requestAborted,
        };
        context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Ids.New().ToString())], "test"));
        context.Request.Method = "POST";
        context.Request.Path = "/v1/orders";
        context.Request.Headers["Idempotency-Key"] = key;
        context.Response.Body = new MemoryStream();
        context.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Parse("/v1/orders"), 0, null, null));
        return context;
    }
}

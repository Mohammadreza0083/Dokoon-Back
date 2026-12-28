using System.Security.Claims;
using System.Text.Json;
using Dokoon.BuildingBlocks.Application.Idempotency;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Dokoon.BuildingBlocks.Web.Tests;

public sealed class IdempotencyEndpointFilterTests
{
    private readonly IIdempotencyStore _store = Substitute.For<IIdempotencyStore>();

    [Theory]
    [InlineData(null, "IDEMPOTENCY_KEY_REQUIRED")]
    [InlineData("has space", "IDEMPOTENCY_KEY_INVALID")]
    [InlineData("bad!", "IDEMPOTENCY_KEY_INVALID")]
    public async Task Invalid_headers_produce_bad_request(string? key, string code)
    {
        var result = await InvokeAsync(key, _ => throw new InvalidOperationException("Handler must not run"));

        ((IStatusCodeHttpResult)result!).StatusCode.ShouldBe(400);
        ((IValueHttpResult)result!).Value.ShouldBeOfType<Microsoft.AspNetCore.Mvc.ProblemDetails>()
            .Extensions["code"].ShouldBe(code);
    }

    [Fact]
    public async Task An_optional_missing_key_passes_through()
    {
        var response = TypedResults.Ok(new { id = 5 });
        (await InvokeAsync(null, _ => ValueTask.FromResult<object?>(response), required: false)).ShouldBeSameAs(response);
        _store.ReceivedCalls().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false, 409)]
    [InlineData(true, 422)]
    public async Task Existing_claims_do_not_invoke_handler(bool mismatch, int status)
    {
        IdempotencyBegin begin = mismatch ? new IdempotencyBegin.Mismatch() : new IdempotencyBegin.InProgress();
        _store.BeginAsync(Arg.Any<string>(), "retry-key", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(begin);

        var response = await InvokeAsync("retry-key", _ => throw new InvalidOperationException("Handler must not run"));

        ((IStatusCodeHttpResult)response!).StatusCode.ShouldBe(status);
    }

    [Theory]
    [InlineData(201)]
    [InlineData(409)]
    [InlineData(422)]
    public async Task Storable_statuses_complete_the_claim_with_the_serialized_response(int status)
    {
        StartClaim();
        var response = TypedResults.Json(new { orderId = 5 }, statusCode: status);

        (await InvokeAsync("retry-key", _ => ValueTask.FromResult<object?>(response))).ShouldBeSameAs(response);

        await _store.Received(1).CompleteAsync(Arg.Any<string>(), "retry-key", status,
            Arg.Is<string>(body => ReadOrderId(body) == 5), Arg.Any<CancellationToken>());
        await _store.DidNotReceiveWithAnyArgs().ReleaseAsync(default!, default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_secret_answer_is_never_written_to_the_store()
    {
        StartClaim();
        var context = new DefaultHttpContext();
        context.Request.Headers[IdempotencyEndpointFilter.HeaderName] = "retry-key";
        var filter = new IdempotencyEndpointFilter(_store, required: true, storeSuccess: false);

        await filter.InvokeAsync(new DefaultEndpointFilterInvocationContext(context),
            _ => ValueTask.FromResult<object?>(TypedResults.Ok(new { value = "secret" })));

        await _store.DidNotReceiveWithAnyArgs().CompleteAsync(default!, default!, default, default!, TestContext.Current.CancellationToken);
        await _store.Received(1).ReleaseAsync(Arg.Any<string>(), "retry-key", Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(400)]
    [InlineData(404)]
    [InlineData(503)]
    public async Task Non_storable_statuses_release_instead_of_completing_the_claim(int status)
    {
        StartClaim();

        await InvokeAsync("retry-key", _ => ValueTask.FromResult<object?>(TypedResults.StatusCode(status)));

        await AssertReleasedAsync();
    }

    [Fact]
    public async Task Exceptions_release_the_claim_and_propagate()
    {
        StartClaim();
        var failure = new InvalidOperationException("Endpoint failed");

        var thrown = await Should.ThrowAsync<InvalidOperationException>(
            () => InvokeAsync("retry-key", _ => throw failure));

        thrown.ShouldBeSameAs(failure);
        await AssertReleasedAsync();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Route_extension_resolves_a_fresh_scoped_store_for_each_request(bool required)
    {
        var builder = WebApplication.CreateBuilder();
        var resolved = new List<IIdempotencyStore>();
        builder.Services.AddScoped(_ =>
        {
            var store = Substitute.For<IIdempotencyStore>();
            store.BeginAsync(Arg.Any<string>(), "retry-key", Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(new IdempotencyBegin.InProgress());
            resolved.Add(store);
            return store;
        });
        await using var app = builder.Build();
        var route = app.MapPost("/orders", () => TypedResults.Ok());
        if (required) route.RequireIdempotencyKey();
        else route.AcceptIdempotencyKey();

        var endpoint = ((IEndpointRouteBuilder)app).DataSources.SelectMany(dataSource => dataSource.Endpoints).Single();
        resolved.ShouldBeEmpty();
        for (var request = 0; request < 2; request++)
        {
            await using var scope = app.Services.CreateAsyncScope();
            using var body = new MemoryStream();
            var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider, RequestAborted = TestContext.Current.CancellationToken };
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Ids.New().ToString())], "test"));
            context.Request.Method = "POST";
            context.Request.Path = "/orders";
            context.Request.Headers["Idempotency-Key"] = "retry-key";
            context.Response.Body = body;
            context.SetEndpoint(endpoint);
            await endpoint.RequestDelegate!(context);
            context.Response.StatusCode.ShouldBe(409);
        }

        resolved.Count.ShouldBe(2);
        resolved[0].ShouldNotBeSameAs(resolved[1]);
    }

    private static int ReadOrderId(string body)
    {
        using var document = JsonDocument.Parse(body);
        return document.RootElement.GetProperty("orderId").GetInt32();
    }

    private async Task AssertReleasedAsync()
    {
        await _store.Received(1).ReleaseAsync(Arg.Any<string>(), "retry-key", Arg.Any<CancellationToken>());
        await _store.DidNotReceiveWithAnyArgs().CompleteAsync(default!, default!, default, default!, TestContext.Current.CancellationToken);
    }

    private void StartClaim()
        => _store.BeginAsync(Arg.Any<string>(), "retry-key", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new IdempotencyBegin.Started());

    private async Task<object?> InvokeAsync(string? key, EndpointFilterDelegate handler, bool required = true)
    {
        var services = new ServiceCollection();
        services.AddOptions();
        await using var provider = services.BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = provider, RequestAborted = TestContext.Current.CancellationToken };
        context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Ids.New().ToString())], "test"));
        context.Request.Method = "POST";
        context.Request.Path = "/v1/test/orders";
        context.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Parse("/v1/test/orders"), 0, null, null));
        if (key is not null) context.Request.Headers["Idempotency-Key"] = key;
        return await new IdempotencyEndpointFilter(_store, required).InvokeAsync(
            EndpointFilterInvocationContext.Create(context), handler);
    }
}

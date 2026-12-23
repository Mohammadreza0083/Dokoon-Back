using System.Text.Json;
using Dokoon.BuildingBlocks.Web.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.BuildingBlocks.Web.Tests;

public sealed class ErrorMappingTests
{
    [Theory]
    [InlineData(ErrorKind.Validation, 422)]
    [InlineData(ErrorKind.NotFound, 404)]
    [InlineData(ErrorKind.Conflict, 409)]
    [InlineData(ErrorKind.Unauthorized, 401)]
    [InlineData(ErrorKind.Forbidden, 403)]
    [InlineData(ErrorKind.RateLimited, 429)]
    [InlineData(ErrorKind.Unexpected, 500)]
    public void Kind_maps_to_status(ErrorKind kind, int status)
        => ErrorHttpMapping.StatusCode(new Error("ANY", "x", kind)).ShouldBe(status);

    [Fact]
    public void Bad_request_code_maps_to_400() => ErrorHttpMapping.StatusCode(CommonErrors.BadRequest).ShouldBe(400);

    [Theory]
    [InlineData("CONFIRM_PASSWORD_INVALID", ErrorKind.Validation, 400)]
    [InlineData("LOCKED", ErrorKind.RateLimited, 423)]
    public void Admin_confirmation_errors_follow_the_http_contract(string code, ErrorKind kind, int status)
        => ErrorHttpMapping.StatusCode(new Error(code, "x", kind)).ShouldBe(status);

    [Fact]
    public async Task Problem_body_has_contract_shape()
    {
        var error = new Error("OUT_OF_ZONE", "Outside the service zone", ErrorKind.Validation) { Details = new Dictionary<string, object?> { ["cityId"] = "c1" } };
        var (status, contentType, json) = await Execute(error.ToProblem());

        status.ShouldBe(422);
        contentType.ShouldStartWith("application/problem+json");
        json.GetProperty("code").GetString().ShouldBe("OUT_OF_ZONE");
        json.GetProperty("message").GetString().ShouldBe("Outside the service zone");
        json.GetProperty("details").GetProperty("cityId").GetString().ShouldBe("c1");
    }

    [Fact]
    public async Task Success_result_uses_success_projection()
    {
        Result<int> r = 7;
        var (status, _, json) = await Execute(r.ToHttpResult(v => Results.Ok(new { v })));
        status.ShouldBe(200);
        json.GetProperty("v").GetInt32().ShouldBe(7);
    }

    private static async Task<(int, string, JsonElement)> Execute(IResult result)
    {
        var ctx = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider(),
            Response = { Body = new MemoryStream() },
        };
        await result.ExecuteAsync(ctx);
        ctx.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(ctx.Response.Body);
        return (ctx.Response.StatusCode, ctx.Response.ContentType ?? "", doc.RootElement.Clone());
    }
}

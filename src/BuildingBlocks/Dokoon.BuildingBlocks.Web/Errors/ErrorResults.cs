using System.Diagnostics;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Dokoon.BuildingBlocks.Web.Errors;

public static class ErrorHttpMapping
{
    public static int StatusCode(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (error.Code == CommonErrors.BadRequest.Code || error.Code == AdminActionErrors.InvalidPasswordCode)
        {
            return StatusCodes.Status400BadRequest;
        }

        if (error.Code == AdminActionErrors.LockedCode)
        {
            return StatusCodes.Status423Locked;
        }

        return error.Kind switch
        {
            ErrorKind.ServiceUnavailable => StatusCodes.Status503ServiceUnavailable,
            ErrorKind.Validation => StatusCodes.Status422UnprocessableEntity,
            ErrorKind.NotFound => StatusCodes.Status404NotFound,
            ErrorKind.Conflict => StatusCodes.Status409Conflict,
            ErrorKind.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorKind.Forbidden => StatusCodes.Status403Forbidden,
            ErrorKind.RateLimited => StatusCodes.Status429TooManyRequests,
            _ => StatusCodes.Status500InternalServerError,
        };
    }
}

public static class ResultHttpExtensions
{
    public static IResult ToProblem(this Error error)
    {
        var extensions = ProblemExtensions(error);

        return Results.Problem(statusCode: ErrorHttpMapping.StatusCode(error), extensions: extensions);
    }

    public static IResult ToHttpResult<T>(this Result<T> result, Func<T, IResult> onSuccess)
    {
        ArgumentNullException.ThrowIfNull(onSuccess);
        return result.IsSuccess ? onSuccess(result.Value) : result.Error.ToProblem();
    }

    /// <summary>
    /// Like <see cref="ToProblem(Error)"/>, but a contract may fix its own status for some codes
    /// (the courier contract answers a wrong OTP with 401, the customer contract with 400).
    /// </summary>
    public static IResult ToProblem(this Error error, IReadOnlyDictionary<string, int> statusByCode)
    {
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(statusByCode);
        var extensions = ProblemExtensions(error);

        var status = statusByCode.TryGetValue(error.Code, out var fixedStatus) ? fixedStatus : ErrorHttpMapping.StatusCode(error);
        return Results.Problem(statusCode: status, extensions: extensions);
    }

    public static IResult ToHttpResult<T>(this Result<T> result, Func<T, IResult> onSuccess, IReadOnlyDictionary<string, int> statusByCode)
    {
        ArgumentNullException.ThrowIfNull(onSuccess);
        return result.IsSuccess ? onSuccess(result.Value) : result.Error.ToProblem(statusByCode);
    }

    public static IResult ToHttpResult(this Result result, Func<IResult> onSuccess, IReadOnlyDictionary<string, int> statusByCode)
    {
        ArgumentNullException.ThrowIfNull(onSuccess);
        return result.IsSuccess ? onSuccess() : result.Error.ToProblem(statusByCode);
    }

    private static Dictionary<string, object?> ProblemExtensions(Error error)
    {
        var extensions = new Dictionary<string, object?> { ["code"] = error.Code, ["message"] = error.Message };
        if (error.Details is not null)
        {
            extensions["details"] = error.Details;
        }

        if (error.RetryAfterSec is { } retryAfter)
        {
            extensions["retryAfterSec"] = retryAfter;
        }

        return extensions;
    }

    public static IResult ToHttpResult(this Result result, Func<IResult> onSuccess)
    {
        ArgumentNullException.ThrowIfNull(onSuccess);
        return result.IsSuccess ? onSuccess() : result.Error.ToProblem();
    }
}

/// <summary>Gives every ProblemDetails the contract's {code, message} and strips internals.</summary>
public static class DokoonProblemDetails
{
    public static void Configure(ProblemDetailsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.CustomizeProblemDetails = context => Apply(context.ProblemDetails, context.HttpContext);
    }

    private static void Apply(ProblemDetails problem, HttpContext http)
    {
        if (!problem.Extensions.ContainsKey("code"))
        {
            var fallback = ForStatus(problem.Status ?? http.Response.StatusCode);
            problem.Extensions["code"] = fallback.Code;
            problem.Extensions["message"] = fallback.Message;
            problem.Detail = null;
        }

        problem.Extensions["traceId"] = Activity.Current?.Id ?? http.TraceIdentifier;
    }

    private static Error ForStatus(int status) => status switch
    {
        StatusCodes.Status401Unauthorized => CommonErrors.Unauthorized,
        StatusCodes.Status403Forbidden => CommonErrors.Forbidden,
        StatusCodes.Status404NotFound => CommonErrors.NotFound,
        StatusCodes.Status409Conflict => CommonErrors.Conflict,
        StatusCodes.Status413PayloadTooLarge => new("UPLOAD_TOO_LARGE", "The upload exceeds the permitted size.", ErrorKind.Validation),
        StatusCodes.Status429TooManyRequests => CommonErrors.RateLimited,
        >= 500 => CommonErrors.Server,
        _ => CommonErrors.BadRequest,
    };
}
